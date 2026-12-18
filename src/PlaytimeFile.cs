using System.IO;

namespace AchievementOverlay;

/// <summary>
/// gbe_fork writes seconds into <c>gse_saves/&lt;appid&gt;/playtime.txt</c>, sometimes without the extension.
/// </summary>
public static class PlaytimeFile
{
    public static bool TryReadSeconds(string? text, out ulong seconds)
    {
        seconds = 0;
        return !string.IsNullOrWhiteSpace(text) && ulong.TryParse(text.Trim(), out seconds);
    }

    /// <summary><c>H:i:s</c>, hours unpadded. 452 is <c>0:07:32</c>.</summary>
    public static string Format(ulong seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}";
    }

    /// <summary><c>Время в игре: 7:56:07</c> or <c>Playtime: 7:56:07</c>, following the UI language.</summary>
    public static string HeaderLabel(ulong seconds) => UiText.T("Playtime:") + " " + Format(seconds);

    /// <summary>The largest value among the saves folders. A newer file wins a tie.</summary>
    public static ulong? Read(IEnumerable<string>? roots, string appId)
    {
        if (roots == null || string.IsNullOrWhiteSpace(appId))
            return null;

        ulong? best = null;
        var bestTime = DateTime.MinValue;
        foreach (var root in roots)
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;
            var folder = Path.Combine(Environment.ExpandEnvironmentVariables(root), appId);
            foreach (var name in new[] { "playtime.txt", "playtime" })
            {
                var path = Path.Combine(folder, name);
                try
                {
                    if (!File.Exists(path))
                        continue;
                    if (!TryReadSeconds(File.ReadAllText(path), out var seconds))
                        continue;
                    var written = File.GetLastWriteTimeUtc(path);
                    if (best == null || seconds > best || (seconds == best && written > bestTime))
                    {
                        best = seconds;
                        bestTime = written;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Logger.Warn($"Could not read playtime '{path}': {ex.Message}");
                }
            }
        }

        return best;
    }
}
