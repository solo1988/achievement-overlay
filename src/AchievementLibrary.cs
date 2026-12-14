using System.IO;

namespace AchievementOverlay;

/// <summary>
/// Reads the achievement lists off disk. The cache supplies games that have a schema, including
/// ones that have never been launched; each GSE Saves folder supplies the unlock file, including
/// games that have no schema and describe themselves. A folder whose name is not an appid — GBE's
/// own <c>settings</c> directory sits beside the per-game ones — is skipped.
/// </summary>
public static class AchievementLibrary
{
    public static IReadOnlyList<GameAchievementList> Load(
        IEnumerable<GameInfo> games, IEnumerable<string> gseSavesPaths, string language)
    {
        var statesByApp = ReadAllStates(gseSavesPaths);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var lists = new List<GameAchievementList>();

        foreach (var game in games)
        {
            if (!seen.Add(game.AppId))
                continue;

            statesByApp.TryGetValue(game.AppId, out var states);
            var definitions = GameCache.LoadDefinitions(game);
            var dir = Path.GetDirectoryName(game.MetadataPath) ?? "";
            lists.Add(AchievementCatalog.Build(game.AppId, game.GameName, definitions, states, dir, language));
        }

        foreach (var (appId, states) in statesByApp)
        {
            if (!seen.Add(appId) || states.Count == 0)
                continue;

            lists.Add(AchievementCatalog.Build(appId, appId, null, states, "", language));
        }

        lists.Sort((a, b) =>
        {
            var byName = string.Compare(a.GameName, b.GameName, StringComparison.CurrentCultureIgnoreCase);
            return byName != 0 ? byName : string.CompareOrdinal(a.AppId, b.AppId);
        });
        return lists;
    }

    /// <summary>
    /// One game. Null when this appid is neither in the cache nor on disk — a matched process whose
    /// folder has not been created yet still returns a list, so the window can say the game has no
    /// achievements rather than looking like the hotkey did nothing.
    /// </summary>
    public static GameAchievementList? LoadOne(
        string appId, IEnumerable<GameInfo> games, IEnumerable<string> gseSavesPaths, string language)
    {
        var game = games.FirstOrDefault(candidate => string.Equals(candidate.AppId, appId, StringComparison.Ordinal));
        var states = ReadStates(gseSavesPaths, appId);
        if (game == null && states == null)
            return null;

        var definitions = game != null ? GameCache.LoadDefinitions(game) : null;
        var dir = game != null ? Path.GetDirectoryName(game.MetadataPath) ?? "" : "";
        return AchievementCatalog.Build(appId, game?.GameName ?? appId, definitions, states, dir, language);
    }

    public static IReadOnlyList<UnlockStamp> ReadStamps(IEnumerable<string> gseSavesPaths)
    {
        var best = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        foreach (var (appId, file) in EnumerateFiles(gseSavesPaths))
        {
            DateTime time;
            try
            {
                time = File.GetLastWriteTimeUtc(file);
            }
            catch (IOException)
            {
                continue;
            }

            if (!best.TryGetValue(appId, out var previous) || time > previous)
                best[appId] = time;
        }

        return best.Select(pair => new UnlockStamp(pair.Key, pair.Value)).ToList();
    }

    private static Dictionary<string, Dictionary<string, AchievementUnlockState>> ReadAllStates(IEnumerable<string> roots)
    {
        var best = new Dictionary<string, (DateTime Time, string Path)>(StringComparer.Ordinal);
        foreach (var (appId, file) in EnumerateFiles(roots))
        {
            DateTime time;
            try
            {
                time = File.GetLastWriteTimeUtc(file);
            }
            catch (IOException)
            {
                continue;
            }

            if (!best.TryGetValue(appId, out var previous) || time >= previous.Time)
                best[appId] = (time, file);
        }

        var result = new Dictionary<string, Dictionary<string, AchievementUnlockState>>(StringComparer.Ordinal);
        foreach (var (appId, (_, path)) in best)
        {
            var states = ReadFile(path, appId);
            if (states != null)
                result[appId] = states;
        }

        return result;
    }

    private static Dictionary<string, AchievementUnlockState>? ReadStates(IEnumerable<string> roots, string appId)
    {
        string? bestPath = null;
        var bestTime = DateTime.MinValue;
        foreach (var (id, file) in EnumerateFiles(roots))
        {
            if (!string.Equals(id, appId, StringComparison.Ordinal))
                continue;

            DateTime time;
            try
            {
                time = File.GetLastWriteTimeUtc(file);
            }
            catch (IOException)
            {
                continue;
            }

            if (bestPath == null || time >= bestTime)
            {
                bestPath = file;
                bestTime = time;
            }
        }

        return bestPath == null ? null : ReadFile(bestPath, appId);
    }

    private static Dictionary<string, AchievementUnlockState>? ReadFile(string path, string appId)
    {
        try
        {
            return AchievementMetadata.ParseUnlockStates(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            Logger.Warn($"Could not read achievements for appid {appId}: {ex.Message}");
            return null;
        }
    }

    private static IEnumerable<(string AppId, string FilePath)> EnumerateFiles(IEnumerable<string> roots)
    {
        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                continue;

            IEnumerable<string> dirs;
            try
            {
                dirs = Directory.GetDirectories(root);
            }
            catch (Exception ex)
            {
                Logger.Warn($"Could not list '{root}': {ex.Message}");
                continue;
            }

            foreach (var dir in dirs)
            {
                var appId = Path.GetFileName(dir);
                // An appid is digits. GBE keeps a 'settings' folder next to the per-game ones.
                if (string.IsNullOrEmpty(appId) || !appId.All(char.IsAsciiDigit))
                    continue;

                var file = Path.Combine(dir, "achievements.json");
                if (File.Exists(file))
                    yield return (appId, file);
            }
        }
    }
}
