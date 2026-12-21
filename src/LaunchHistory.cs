using System.IO;
using System.Text.Json;

namespace AchievementOverlay;

/// <summary>
/// Appid → last launch, as Unix UTC seconds. The library sorts by this together with save-file times.
/// </summary>
public sealed class LaunchHistory
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<string, long> _launches;

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "cache", "launch-history.json");

    public LaunchHistory(string path)
    {
        _path = path;
        _launches = Load(path);
    }

    public void RecordLaunch(string appId, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return;

        var stamp = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)).ToUnixTimeSeconds();
        lock (_gate)
        {
            if (_launches.TryGetValue(appId, out var previous) && previous >= stamp)
                return;
            _launches[appId] = stamp;
            Save();
        }
    }

    public long GetLastLaunch(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
            return 0;
        lock (_gate)
            return _launches.TryGetValue(appId, out var stamp) ? stamp : 0;
    }

    /// <summary>
    /// The newest of a recorded launch, the playtime file, the unlock file, and the newest unlock.
    /// </summary>
    public static long LastPlayedUtc(
        string appId,
        IEnumerable<string>? savesRoots,
        LaunchHistory? history,
        long mostRecentUnlock)
    {
        var best = Math.Max(history?.GetLastLaunch(appId) ?? 0, mostRecentUnlock);
        if (savesRoots == null || string.IsNullOrWhiteSpace(appId))
            return best;

        foreach (var root in savesRoots)
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;
            var folder = Path.Combine(Environment.ExpandEnvironmentVariables(root), appId);
            foreach (var name in new[] { "playtime.txt", "playtime", "achievements.json" })
                best = Math.Max(best, FileStamp(Path.Combine(folder, name)));
        }

        return best;
    }

    private static long FileStamp(string path)
    {
        try
        {
            return File.Exists(path)
                ? new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds()
                : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static Dictionary<string, long> Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return new Dictionary<string, long>(StringComparer.Ordinal);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(path), JsonOptions);
            return parsed == null
                ? new Dictionary<string, long>(StringComparer.Ordinal)
                : new Dictionary<string, long>(parsed, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Logger.Warn($"Launch history '{path}': {ex.Message}");
            return new Dictionary<string, long>(StringComparer.Ordinal);
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_launches, JsonOptions));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Warn($"Launch history '{_path}': {ex.Message}");
        }
    }
}
