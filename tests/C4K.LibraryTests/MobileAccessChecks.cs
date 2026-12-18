using System.Text.Json;
using C4K;

static class MobileAccessChecks
{
    public static void Run(string directory, Action<bool, string> check)
    {
        var root = Path.Combine(directory, "mobile-auth"); Directory.CreateDirectory(root);
        var clock = new MobileClock();
        var access = new MobileAccess(root, clock);
        string Invite() => JsonSerializer.SerializeToElement(access.Invite()).GetProperty("code").GetString()!;
        check(access.Authenticate(null) is null && access.Authenticate("invalid") is null, "Mobile rejects missing/random session");
        var code = Invite();
        var paired = access.Pair(code, "Telefone\nfixture")!.Value;
        check(access.Authenticate(paired.Token)?.Name == "Telefonefixture", "Mobile authenticates and strips control characters");
        check(access.Pair(code, "Replay") is null, "Mobile invitation is single use");
        check(!File.ReadAllText(Path.Combine(root, "mobile-sessions.json")).Contains(paired.Token), "Mobile persists only session token hash");
        var restarted = new MobileAccess(root, clock);
        check(restarted.Authenticate(paired.Token) is not null, "Mobile session survives process restart");
        check(MobileAccess.ValidCsrf(paired.Session, paired.Session.Csrf) && !MobileAccess.ValidCsrf(paired.Session, "wrong"), "Mobile validates per-session CSRF");
        restarted.Revoke(paired.Session.Id);
        check(new MobileAccess(root, clock).Authenticate(paired.Token) is null, "Mobile revocation persists across restart");
        code = Invite(); clock.Advance(TimeSpan.FromMinutes(6));
        check(access.Pair(code, "Expired") is null, "Mobile invitation expires");
        code = Invite(); for (var i = 0; i < 5; i++) access.Pair("bad", "Attempt");
        check(access.Pair(code, "Locked") is null, "Mobile locks invitation after five invalid attempts");
        clock.Advance(TimeSpan.FromMinutes(2)); code = Invite();
        var results = Enumerable.Range(0, 8).AsParallel().Select(_ => access.Pair(code, "Concurrent")).ToArray();
        check(results.Count(r => r is not null) == 1, "Mobile concurrent redemption creates one session");
        var token = results.Single(r => r is not null)!.Value.Token;
        clock.Advance(TimeSpan.FromDays(31));
        check(access.Authenticate(token) is null, "Mobile session has absolute 30-day expiry");
        code = Invite(); access.Revoke(null);
        check(access.Pair(code, "Revoked invite") is null && access.Authenticate(paired.Token) is null, "Mobile revoke all invalidates sessions and invitation");
        check(MobileTls.PrivateAddress(System.Net.IPAddress.Parse("192.168.1.4")) && !MobileTls.PrivateAddress(System.Net.IPAddress.Parse("8.8.8.8")), "Mobile listener rejects public addresses");
    }
    private sealed class MobileClock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now += duration;
    }
}
