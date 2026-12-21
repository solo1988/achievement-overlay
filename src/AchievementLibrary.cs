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
        IEnumerable<GameInfo> games, IEnumerable<string> gseSavesPaths, string language,
        AchievementSchemaCache? cache = null, LaunchHistory? history = null)
    {
        var saves = gseSavesPaths as IReadOnlyList<string> ?? gseSavesPaths.ToList();
        var statesByApp = ReadAllStates(saves);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var lists = new List<GameAchievementList>();

        foreach (var game in games)
        {
            if (!seen.Add(game.AppId))
                continue;

            statesByApp.TryGetValue(game.AppId, out var states);
            var (definitions, dir) = AchievementSchemas.For(game.AppId, game, cache);
            lists.Add(Stamp(AchievementCatalog.Build(game.AppId, game.GameName, definitions, states, dir, language), saves, history));
        }

        foreach (var (appId, states) in statesByApp)
        {
            if (!seen.Add(appId) || states.Count == 0)
                continue;

            // No steam_settings left. The cache is the schema, when this game was read before.
            var (definitions, dir) = AchievementSchemas.For(appId, null, cache);
            lists.Add(Stamp(AchievementCatalog.Build(appId, appId, definitions, states, dir, language), saves, history));
        }

        return AchievementCatalog.SortGames(lists);
    }

    private static GameAchievementList Stamp(GameAchievementList game, IEnumerable<string> saves, LaunchHistory? history) =>
        game.WithLastPlayed(LaunchHistory.LastPlayedUtc(game.AppId, saves, history, game.MostRecentUnlock));

    /// <summary>
    /// One game. Null when this appid is neither in the cache nor on disk — a matched process whose
    /// folder has not been created yet still returns a list, so the window can say the game has no
    /// achievements rather than looking like the hotkey did nothing.
    /// </summary>
    public static GameAchievementList? LoadOne(
        string appId, IEnumerable<GameInfo> games, IEnumerable<string> gseSavesPaths, string language,
        AchievementSchemaCache? cache = null)
    {
        var game = games.FirstOrDefault(candidate => string.Equals(candidate.AppId, appId, StringComparison.Ordinal));
        var states = ReadStates(gseSavesPaths, appId);
        var (definitions, dir) = AchievementSchemas.For(appId, game, cache);
        if (game == null && states == null && definitions == null)
            return null;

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
