namespace AchievementOverlay;

/// <summary>How <see cref="RunningGame.Choose"/> decided which game the current-game list should open.</summary>
public enum RunningGameHow
{
    None,
    Foreground,
    RunningProcess,
    LastActive,
    NewestFile
}

/// <summary>A game the cache can place on disk, so a process path can be matched to it.</summary>
public readonly record struct KnownInstall(string AppId, string Root);

/// <summary>One achievements.json, for the fallback that does not need a running process.</summary>
public readonly record struct UnlockStamp(string AppId, DateTime LastWriteUtc);

public readonly record struct RunningGameChoice(string? AppId, RunningGameHow How);

/// <summary>
/// Picks the game whose achievement list a hotkey should open. The app never hooks or injects into
/// a game; the only process fact it uses is the executable path, the same kind of read it already
/// does for the foreground window's monitor. A self-describing game has no install folder, so a
/// process path cannot name it — the unlock file written most recently, or the game that just
/// updated one this session, is the fallback.
/// </summary>
public static class RunningGame
{
    public static RunningGameChoice Choose(
        string? foregroundExe,
        IEnumerable<string>? runningExes,
        IEnumerable<KnownInstall> installs,
        string? lastActiveAppId,
        IEnumerable<UnlockStamp> unlocks)
    {
        var installList = installs as IReadOnlyList<KnownInstall> ?? installs.ToList();
        var unlockList = unlocks as IReadOnlyList<UnlockStamp> ?? unlocks.ToList();

        if (!string.IsNullOrWhiteSpace(foregroundExe))
        {
            var matched = MatchInstall(foregroundExe, installList);
            if (matched != null)
                return new RunningGameChoice(matched, RunningGameHow.Foreground);
        }

        var runningIds = new List<string>();
        if (runningExes != null)
        {
            foreach (var exe in runningExes)
            {
                if (string.IsNullOrWhiteSpace(exe))
                    continue;

                var matched = MatchInstall(exe, installList);
                if (matched != null && !runningIds.Contains(matched, StringComparer.Ordinal))
                    runningIds.Add(matched);
            }
        }

        if (runningIds.Count == 1)
            return new RunningGameChoice(runningIds[0], RunningGameHow.RunningProcess);

        if (runningIds.Count > 1)
        {
            var amongRunning = unlockList.Where(stamp => runningIds.Contains(stamp.AppId, StringComparer.Ordinal));
            return new RunningGameChoice(Newest(amongRunning) ?? runningIds[0], RunningGameHow.RunningProcess);
        }

        if (!string.IsNullOrEmpty(lastActiveAppId) && IsKnown(lastActiveAppId, installList, unlockList))
            return new RunningGameChoice(lastActiveAppId, RunningGameHow.LastActive);

        var newest = Newest(unlockList);
        return newest == null
            ? new RunningGameChoice(null, RunningGameHow.None)
            : new RunningGameChoice(newest, RunningGameHow.NewestFile);
    }

    /// <summary>
    /// The panel's narrower question: is a tracked game actually running? The unlock file can name
    /// a game that has just exited, which is right for the achievement list but would keep the
    /// gamepad panel on it instead of opening the library.
    /// </summary>
    public static RunningGameChoice ChooseRunning(
        string? foregroundExe,
        IEnumerable<string>? runningExes,
        IEnumerable<KnownInstall> installs,
        IEnumerable<UnlockStamp> unlocks)
    {
        var choice = Choose(foregroundExe, runningExes, installs, null, unlocks);
        return choice.How is RunningGameHow.Foreground or RunningGameHow.RunningProcess
            ? choice
            : new RunningGameChoice(null, RunningGameHow.None);
    }

    /// <summary>
    /// The install an executable has to sit inside. That is the directory named
    /// <paramref name="gameName"/> walking up from the schema — the first-level folder under a
    /// configured games path, which is what the scanner named the game after. When the name is not
    /// in the path, the parent of <c>steam_settings</c> is the best folder the schema path still names.
    /// </summary>
    public static string InstallRoot(string gameName, string metadataPath)
    {
        var parts = Split(metadataPath);
        if (!string.IsNullOrEmpty(gameName))
        {
            for (var i = parts.Count - 1; i >= 0; i--)
            {
                if (!string.Equals(parts[i], gameName, StringComparison.OrdinalIgnoreCase))
                    continue;

                return string.Join("\\", parts.Take(i + 1));
            }
        }

        // achievements.json, then steam_settings, then the folder that contains that.
        if (parts.Count >= 3)
            return string.Join("\\", parts.Take(parts.Count - 2));

        return Canonical(metadataPath);
    }

    /// <summary>
    /// The appid whose install folder contains <paramref name="exePath"/>. The deepest folder wins,
    /// so a game installed inside another game's directory is the one that matches.
    /// </summary>
    public static string? MatchInstall(string? exePath, IEnumerable<KnownInstall> installs)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return null;

        string? bestId = null;
        var bestLength = -1;

        foreach (var install in installs.OrderBy(install => install.AppId, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(install.Root))
                continue;

            var root = Canonical(install.Root);
            if (!IsUnder(exePath, root) || root.Length <= bestLength)
                continue;

            bestLength = root.Length;
            bestId = install.AppId;
        }

        return bestId;
    }

    private static bool IsKnown(string appId, IReadOnlyList<KnownInstall> installs, IReadOnlyList<UnlockStamp> unlocks) =>
        installs.Any(install => string.Equals(install.AppId, appId, StringComparison.Ordinal))
        || unlocks.Any(stamp => string.Equals(stamp.AppId, appId, StringComparison.Ordinal));

    private static string? Newest(IEnumerable<UnlockStamp> stamps)
    {
        string? best = null;
        var bestTime = DateTime.MinValue;
        var any = false;

        foreach (var stamp in stamps)
        {
            if (!any || stamp.LastWriteUtc > bestTime
                || (stamp.LastWriteUtc == bestTime && string.CompareOrdinal(stamp.AppId, best) < 0))
            {
                any = true;
                best = stamp.AppId;
                bestTime = stamp.LastWriteUtc;
            }
        }

        return best;
    }

    /// <summary>
    /// Path comparison without <see cref="Path.GetFullPath"/>, so a Windows path can be reasoned
    /// about in a test on any OS and a path that does not exist still matches. Separator-insensitive,
    /// and a folder never matches a longer name that merely shares its prefix.
    /// </summary>
    internal static bool IsUnder(string path, string folder)
    {
        var candidate = Canonical(path);
        var root = Canonical(folder);
        if (root.Length == 0 || candidate.Length < root.Length)
            return false;

        if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return false;

        return candidate.Length == root.Length || candidate[root.Length] == '\\';
    }

    private static string Canonical(string path)
    {
        var slash = path.Replace('/', '\\');
        while (slash.Contains("\\\\", StringComparison.Ordinal))
            slash = slash.Replace("\\\\", "\\", StringComparison.Ordinal);

        return slash.TrimEnd('\\');
    }

    private static List<string> Split(string path) =>
        Canonical(path).Split('\\', StringSplitOptions.RemoveEmptyEntries).ToList();
}
