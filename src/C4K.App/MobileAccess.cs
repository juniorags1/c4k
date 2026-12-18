using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;

namespace C4K;

public sealed record MobileTls(string Address, int Port, string CertificateThumbprint, string RootThumbprint)
{
    public string Origin => $"https://{Address}:{Port}";
    public static MobileTls? Load(string directory)
    {
        var file = Path.Combine(directory, "mobile-tls.json");
        if (!File.Exists(file)) return null;
        var value = JsonSerializer.Deserialize<MobileTls>(File.ReadAllText(file));
        if (value is null || value.Port is < 1024 or > 65535 || !IPAddress.TryParse(value.Address, out var ip)
            || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork || !PrivateAddress(ip))
            throw new InvalidOperationException("Configuração HTTPS móvel inválida. Execute scripts/Enable-MobileAccess.ps1.");
        return value;
    }
    public static bool PrivateAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes();
        return IPAddress.IsLoopback(ip) || b.Length == 4 && (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and <= 31);
    }
    public X509Certificate2 Certificate()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        var certificate = store.Certificates.Find(X509FindType.FindByThumbprint, CertificateThumbprint, false).OfType<X509Certificate2>().SingleOrDefault();
        if (certificate is null || !certificate.HasPrivateKey || certificate.NotBefore.ToUniversalTime() > DateTime.UtcNow || certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow
            || !certificate.MatchesHostname(Address, allowWildcards: false, allowCommonName: false))
            throw new InvalidOperationException("Certificado móvel ausente, expirado ou incompatível com o IP. Renove pelo script de configuração.");
        return certificate;
    }
    public byte[] RootCertificate()
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        using var root = store.Certificates.Find(X509FindType.FindByThumbprint, RootThumbprint, false).OfType<X509Certificate2>().Single();
        return root.Export(X509ContentType.Cert);
    }
}

public sealed record MobileSession(string Id, string TokenHash, string Csrf, string Name, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
public sealed record MobilePairInput(string Code, string Name);

public sealed class MobileAccess
{
    public const string Cookie = "__Host-C4K-Mobile";
    private readonly object gate = new();
    private readonly string path;
    private readonly TimeProvider clock;
    private List<MobileSession> sessions;
    private string? pairingHash;
    private DateTimeOffset pairingExpiry;
    private int attempts;
    private readonly Queue<DateTimeOffset> requests = new();
    public MobileAccess(string directory, TimeProvider? clock = null)
    {
        this.clock = clock ?? TimeProvider.System;
        path = Path.Combine(directory, "mobile-sessions.json");
        sessions = File.Exists(path) ? JsonSerializer.Deserialize<List<MobileSession>>(File.ReadAllText(path)) ?? [] : [];
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private void Save()
    {
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(sessions));
        File.Move(path + ".tmp", path, true);
    }
    public object Invite()
    {
        lock (gate)
        {
            var code = RandomNumberGenerator.GetInt32(100_000_000).ToString("D8", System.Globalization.CultureInfo.InvariantCulture);
            pairingHash = Hash(code); pairingExpiry = clock.GetUtcNow().AddMinutes(5); attempts = 0;
            return new { code, expiresAt = pairingExpiry };
        }
    }
    public (string Token, MobileSession Session)? Pair(string? code, string? name)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            while (requests.TryPeek(out var previous) && previous < now.AddMinutes(-1)) requests.Dequeue();
            if (requests.Count >= 10) return null;
            requests.Enqueue(now);
            if (pairingHash is null || pairingExpiry <= now || attempts >= 5) return null;
            attempts++;
            if (code is null || code.Length != 8 || !code.All(char.IsAsciiDigit) || !CryptographicOperations.FixedTimeEquals(Convert.FromHexString(Hash(code)), Convert.FromHexString(pairingHash))) return null;
            var token = AppSettings.NewToken();
            var session = new MobileSession(Guid.NewGuid().ToString("N"), Hash(token), AppSettings.NewToken(),
                new string((name ?? "Celular").Where(c => !char.IsControl(c)).Take(60).ToArray()), now, now.AddDays(30));
            var updated = sessions.Where(s => s.ExpiresAt > now).ToList();
            if (updated.Count >= 16) return null;
            updated.Add(session);
            var previousSessions = sessions;
            sessions = updated;
            try { Save(); } catch { sessions = previousSessions; throw; }
            pairingHash = null;
            return (token, session);
        }
    }
    public MobileSession? Authenticate(string? token)
    {
        if (token is null || token.Length != 64) return null;
        var hash = Hash(token);
        lock (gate) return sessions.FirstOrDefault(s => s.ExpiresAt > clock.GetUtcNow() && CryptographicOperations.FixedTimeEquals(Convert.FromHexString(s.TokenHash), Convert.FromHexString(hash)));
    }
    public object Devices()
    {
        lock (gate) return sessions.Where(s => s.ExpiresAt > clock.GetUtcNow()).Select(s => new { s.Id, s.Name, s.CreatedAt, s.ExpiresAt }).ToArray();
    }
    public void Revoke(string? id)
    {
        lock (gate)
        {
            var previous = sessions;
            sessions = sessions.Where(s => id is not null && s.Id != id).ToList();
            try { Save(); } catch { sessions = previous; throw; }
            if (id is null) pairingHash = null;
        }
    }
    public static bool ValidCsrf(MobileSession session, string supplied) => supplied.Length == session.Csrf.Length
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(supplied), Encoding.UTF8.GetBytes(session.Csrf));
}
