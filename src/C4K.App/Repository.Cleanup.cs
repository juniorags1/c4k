using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace C4K;

public sealed record CleanupEntry(string VideoId, string Type, DateTimeOffset WatchedAt, DateTimeOffset DeleteAfter,
    DateTimeOffset NextAttempt, string? Error, bool Completed);

public sealed partial class Repository
{
    private void InitializeCleanup()
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS watched_cleanup(
                video_id TEXT PRIMARY KEY, type TEXT NOT NULL, watched_at TEXT NOT NULL,
                delete_after TEXT NOT NULL, next_attempt TEXT NOT NULL, error TEXT, completed INTEGER NOT NULL DEFAULT 0);
            CREATE TABLE IF NOT EXISTS watched_state(video_id TEXT PRIMARY KEY,type TEXT NOT NULL,watched INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS cleanup_migrations(name TEXT PRIMARY KEY);
            """;
        cmd.ExecuteNonQuery();
    }

    public static bool PlaybackCompleted(long? time, long? duration) =>
        duration > 0 && time >= 0 && time <= duration && (decimal)time.Value / duration.Value >= 0.90m;

    private static void ObserveCleanup(SqliteConnection db, SqliteTransaction tx, string type, string id, string action, string? videos)
    {
        var ids = type == "movie" ? new[] { id } : (videos ?? (id.Contains(':') ? id : "")).Split(',');
        foreach (var video in ids.Distinct())
        {
            if (!MediaFiles.ValidId(video) || (type == "movie" ? video.Contains(':') : EpisodePlanner.Position(video, id.Split(':')[0]) is null)) continue;
            using var cmd = db.CreateCommand(); cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO watched_state VALUES($id,$type,$watched) ON CONFLICT(video_id) DO UPDATE SET watched=$watched";
            cmd.Parameters.AddWithValue("$id", video); cmd.Parameters.AddWithValue("$type", type);
            cmd.Parameters.AddWithValue("$watched", action == "watched" ? 1 : 0); cmd.ExecuteNonQuery();
            if (action == "unwatched")
            {
                // Cancel the entire season, including episodes not currently in the catalog.
                cmd.CommandText = type == "movie" ? "DELETE FROM watched_cleanup WHERE video_id=$id" :
                    "DELETE FROM watched_cleanup WHERE type='series' AND video_id LIKE $prefix";
                cmd.Parameters.AddWithValue("$prefix", string.Join(':', video.Split(':').Take(2)) + ":%"); cmd.ExecuteNonQuery();
            }
            else if (type == "movie") ScheduleCleanup(db, tx, video, type, DateTimeOffset.UtcNow);
        }
    }

    private static void ScheduleCleanup(SqliteConnection db, SqliteTransaction tx, string video, string type, DateTimeOffset now)
    {
        using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO watched_cleanup(video_id,type,watched_at,delete_after,next_attempt)
            VALUES($id,$type,$at,$due,$due) ON CONFLICT(video_id) DO NOTHING;
            """;
        cmd.Parameters.AddWithValue("$id", video); cmd.Parameters.AddWithValue("$type", type);
        cmd.Parameters.AddWithValue("$at", now.ToString("O")); cmd.Parameters.AddWithValue("$due", now.AddDays(3).ToString("O")); cmd.ExecuteNonQuery();
    }

    public void RecoverWatchedHistory()
    {
        using var db = Open(); using var tx = db.BeginTransaction(); using var cmd = db.CreateCommand(); cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM cleanup_migrations WHERE name='completion90-season-v1'";
        if (Convert.ToInt32(cmd.ExecuteScalar()) != 0) return;
        cmd.CommandText = "DELETE FROM watched_cleanup WHERE type='series';"; cmd.ExecuteNonQuery();
        cmd.CommandText = """SELECT resource,type,video_id,action,"current_time",duration,changed_videos FROM activity ORDER BY id""";
        var events = new List<(string Resource,string Type,string Id,string Action,long? Time,long? Duration,string? Videos)>();
        using (var r = cmd.ExecuteReader())
            while (r.Read()) events.Add((r.GetString(0),r.GetString(1),r.GetString(2),r.GetString(3),r.IsDBNull(4)?null:r.GetInt64(4),r.IsDBNull(5)?null:r.GetInt64(5),r.IsDBNull(6)?null:r.GetString(6)));
        foreach (var e in events)
            if (e.Resource == "library" && e.Action is "watched" or "unwatched") ObserveCleanup(db,tx,e.Type,e.Id,e.Action,e.Videos);
            else if (e.Resource == "player" && e.Action is "pause" or "stop" && PlaybackCompleted(e.Time,e.Duration)) ObserveCleanup(db,tx,e.Type,e.Id,"watched",null);
        cmd.CommandText = "INSERT INTO cleanup_migrations VALUES('completion90-season-v1')"; cmd.ExecuteNonQuery(); tx.Commit();
    }

    public HashSet<string> WatchedVideos()
    {
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT video_id FROM watched_state WHERE watched=1";
        using var r=cmd.ExecuteReader();var ids=new HashSet<string>();while(r.Read())ids.Add(r.GetString(0));return ids;
    }

    public List<string> CleanupSeries()
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT video_id FROM watched_state WHERE type='series' AND watched=1";
        using var r = cmd.ExecuteReader(); var ids = new List<string>(); while(r.Read()) ids.Add(r.GetString(0).Split(':')[0]);
        return ids.Distinct().ToList();
    }

    public void ApplySeasonMetadata(string series, JsonElement root, DateTimeOffset now)
    {
        if (!root.TryGetProperty("meta",out var meta) || !meta.TryGetProperty("id",out var identity) || identity.GetString()!=series ||
            !meta.TryGetProperty("videos",out var videos) || videos.ValueKind!=JsonValueKind.Array) return;
        var episodes = videos.EnumerateArray().Where(v=>v.TryGetProperty("id",out var id) && id.ValueKind==JsonValueKind.String)
            .Select(v=>(Video:v,Id:v.GetProperty("id").GetString()!)).Where(v=>EpisodePlanner.Position(v.Id,series)!=null).ToList();
        using var db = Open(); using var tx = db.BeginTransaction();
        foreach(var season in episodes.GroupBy(v=>EpisodePlanner.Position(v.Id,series)!.Value.Season))
        {
            var last = season.OrderBy(v=>EpisodePlanner.Position(v.Id,series)!.Value.Episode).Last();
            // A later season or explicit ended status confirms the boundary. An airing season stays pending.
            var ended = meta.TryGetProperty("status",out var status) && status.ValueKind==JsonValueKind.String &&
                string.Equals(status.GetString(),"Ended",StringComparison.OrdinalIgnoreCase);
            if (!ended && !episodes.Any(v=>EpisodePlanner.Position(v.Id,series)!.Value.Season>season.Key)) continue;
            if (season.Any(v=>!v.Video.TryGetProperty("released",out var release) || !DateTimeOffset.TryParse(release.GetString(),out var date) || date>now)) continue;
            using var cmd=db.CreateCommand();cmd.Transaction=tx;
            cmd.CommandText="SELECT watched FROM watched_state WHERE video_id=$id";cmd.Parameters.AddWithValue("$id",last.Id);
            if (Convert.ToInt32(cmd.ExecuteScalar() ?? 0)!=1) continue;
            cmd.CommandText="SELECT COUNT(*) FROM watched_state WHERE watched=0 AND video_id LIKE $prefix";
            cmd.Parameters.AddWithValue("$prefix",series+":"+season.Key+":%");
            if (Convert.ToInt32(cmd.ExecuteScalar())!=0) continue;
            cmd.CommandText="SELECT COUNT(*) FROM watched_cleanup WHERE type='series' AND video_id LIKE $prefix";
            if (Convert.ToInt32(cmd.ExecuteScalar())!=0) continue;
            foreach(var item in Media().Where(m=>m.Type=="series" && EpisodePlanner.Position(m.VideoId,series)?.Season==season.Key))
                ScheduleCleanup(db,tx,item.VideoId,"series",now);
        }
        tx.Commit();
    }

    public List<CleanupEntry> CleanupEntries()
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT video_id,type,watched_at,delete_after,next_attempt,error,completed FROM watched_cleanup";
        using var r = cmd.ExecuteReader(); var entries = new List<CleanupEntry>();
        while (r.Read()) entries.Add(new(r.GetString(0), r.GetString(1), DateTimeOffset.Parse(r.GetString(2)),
            DateTimeOffset.Parse(r.GetString(3)), DateTimeOffset.Parse(r.GetString(4)), r.IsDBNull(5) ? null : r.GetString(5), r.GetInt32(6) != 0));
        return entries;
    }

    public void CleanupResult(string videoId, DateTimeOffset now, string? error)
    {
        using var db = Open(); using var cmd = db.CreateCommand();
        cmd.CommandText = "UPDATE watched_cleanup SET completed=$done,error=$error,next_attempt=$next WHERE video_id=$id";
        cmd.Parameters.AddWithValue("$id", videoId); cmd.Parameters.AddWithValue("$done", error is null ? 1 : 0);
        cmd.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$next", now.AddHours(1).ToString("O")); cmd.ExecuteNonQuery();
    }
}
