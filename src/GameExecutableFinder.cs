using System.IO;

namespace AchievementOverlay;

/// <summary>
/// Picks the game executable under an install folder. Helpers, installers and anti-cheat
/// binaries are skipped; a name that matches the game, a root-level file, and a larger
/// binary all raise the score.
/// </summary>
public static class GameExecutableFinder
{
    private static readonly string[] SkipFolders =
    [
        "_CommonRedist", "Redist", "DirectX", "Support", "Installers", "steam_settings", "ThirdParty",
        "GENERATE_ACHIEVS", "generate_emu_config", "_OUTPUT"
    ];

    public static bool IsLaunchablePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;
        var extension = Path.GetExtension(path);
        return extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsGeneratorPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        var parts = path.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(part => part.Equals("GENERATE_ACHIEVS", StringComparison.OrdinalIgnoreCase)))
            return true;

        return path.Contains("generate_emu_config", StringComparison.OrdinalIgnoreCase)
            || path.Contains("_OUTPUT", StringComparison.OrdinalIgnoreCase);
    }

    public static string? Find(string? installRoot, string? gameName)
    {
        if (string.IsNullOrWhiteSpace(installRoot) || !Directory.Exists(installRoot) || IsGeneratorPath(installRoot))
            return null;

        string? best = null;
        var bestScore = int.MinValue;
        foreach (var path in Enumerate(installRoot, 0, 4))
        {
            var score = Score(path, installRoot, gameName);
            if (score <= bestScore)
                continue;
            bestScore = score;
            best = path;
        }

        return bestScore > 0 ? best : null;
    }

    public static int Score(string exePath, string installRoot, string? gameName)
    {
        var file = Path.GetFileNameWithoutExtension(exePath) ?? "";
        var lower = file.ToLowerInvariant();
        if (IsRejected(lower) || InSkippedFolder(exePath, installRoot))
            return int.MinValue / 4;

        var score = 10;
        var extension = Path.GetExtension(exePath);
        if (extension.Equals(".bat", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase))
            score -= 8;
        foreach (var token in Tokens(gameName).Concat(Tokens(Path.GetFileName(installRoot.TrimEnd('\\', '/')))))
        {
            if (token.Length >= 3 && lower.Contains(token, StringComparison.Ordinal))
                score += 40;
        }

        var relative = Relative(exePath, installRoot);
        var depth = relative.Count(ch => ch == '\\' || ch == '/');
        if (depth == 0)
            score += 25;
        if (relative.Contains("Binaries\\Win64", StringComparison.OrdinalIgnoreCase)
            || relative.Contains("Binaries/Win64", StringComparison.OrdinalIgnoreCase))
            score += 20;
        if (lower.EndsWith("-win64-shipping", StringComparison.Ordinal) || lower.Contains("win64-shipping"))
            score += 35;

        try
        {
            var size = new FileInfo(exePath).Length;
            if (size > 0)
                score += (int)Math.Min(30, Math.Log2(size));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return score - depth * 4;
    }

    public static bool IsRejected(string fileNameWithoutExtension)
    {
        var name = fileNameWithoutExtension.ToLowerInvariant();
        return Starts(name, "unins", "uninstall", "setup", "install", "vcredist", "dxsetup", "dotnet", "ue4prereq", "ue5prereq")
            || name.Contains("prereq", StringComparison.Ordinal)
            || name.Contains("crash", StringComparison.Ordinal)
            || Starts(name, "easyanticheat", "battleye", "steam", "coldclient", "webhelper", "cef")
            || Starts(name, "updater", "config", "settings", "editor", "server", "benchmark", "7z")
            || name.Contains("generate_emu_config", StringComparison.Ordinal)
            || name.Contains("generate_achievs", StringComparison.Ordinal);
    }

    private static IEnumerable<string> Enumerate(string root, int depth, int maxDepth)
    {
        foreach (var pattern in new[] { "*.exe", "*.bat", "*.cmd" })
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, pattern);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                yield break;
            }

            foreach (var file in files)
                yield return file;
        }

        if (depth >= maxDepth)
            yield break;

        IEnumerable<string> dirs;
        try
        {
            dirs = Directory.EnumerateDirectories(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var dir in dirs)
        {
            var name = Path.GetFileName(dir);
            if (SkipFolders.Any(skip => string.Equals(skip, name, StringComparison.OrdinalIgnoreCase)))
                continue;
            foreach (var nested in Enumerate(dir, depth + 1, maxDepth))
                yield return nested;
        }
    }

    private static bool InSkippedFolder(string exePath, string installRoot)
    {
        var relative = Relative(exePath, installRoot);
        return relative.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries)
            .SkipLast(1)
            .Any(part => SkipFolders.Any(skip => string.Equals(skip, part, StringComparison.OrdinalIgnoreCase)));
    }

    private static string Relative(string path, string root)
    {
        var full = path.Replace('/', '\\');
        var prefix = root.Replace('/', '\\').TrimEnd('\\') + "\\";
        return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full[prefix.Length..] : Path.GetFileName(path);
    }

    private static IEnumerable<string> Tokens(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            yield break;
        var current = new System.Text.StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(char.ToLowerInvariant(ch));
                continue;
            }

            if (current.Length > 0)
            {
                yield return current.ToString();
                current.Clear();
            }
        }

        if (current.Length > 0)
            yield return current.ToString();
    }

    private static bool Starts(string name, params string[] prefixes) =>
        prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal));
}
