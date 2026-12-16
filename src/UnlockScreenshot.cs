using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;

namespace AchievementOverlay;

/// <summary>
/// A PNG of the monitor the game is on, taken once an achievement is fully obtained. Progress
/// ticks are not unlocks, and an achievement already on disk at startup is not one either.
/// </summary>
public static class UnlockScreenshot
{
    /// <summary>
    /// The popup's slide-in is 300 ms. Waiting past that is what puts the popup in the picture.
    /// </summary>
    public static readonly TimeSpan DelayAfterPopup = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// True only for the transition that makes an achievement earned. A progress increase leaves
    /// <paramref name="nowEarned"/> false, and the baseline recorded at startup is already earned.
    /// </summary>
    public static bool ShouldCapture(bool alreadyRecordedAsEarned, bool nowEarned)
        => nowEarned && !alreadyRecordedAsEarned;

    public static string FilePath(string root, string gameName, string achievementName, DateTime localTime)
    {
        var folder = Path.Combine(root, Sanitize(gameName, "game"));
        var stamp = localTime.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        return Path.Combine(folder, $"{stamp}_{Sanitize(achievementName, "achievement")}.png");
    }

    public static string Sanitize(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        var invalid = Path.GetInvalidFileNameChars();
        var chars = new char[value.Length];
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            chars[i] = c < 32 || Array.IndexOf(invalid, c) >= 0 ? '_' : c;
        }

        var text = new string(chars).Trim().TrimEnd('.', ' ');
        if (text.Length > 80)
            text = text[..80].Trim().TrimEnd('.', ' ');

        return text.Length == 0 ? fallback : text;
    }

    /// <summary>The monitor whose bounds contain the window's centre, or the primary one.</summary>
    public static Rectangle MonitorContaining(Rectangle window, IReadOnlyList<Rectangle> monitors, Rectangle primary)
    {
        if (window.Width <= 0 || window.Height <= 0 || monitors.Count == 0)
            return primary;

        var x = window.Left + window.Width / 2;
        var y = window.Top + window.Height / 2;
        foreach (var monitor in monitors)
        {
            if (monitor.Contains(x, y))
                return monitor;
        }

        return primary;
    }

    private static readonly object SaveGate = new();

    public static void Save(string path, Rectangle bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new ArgumentException("The monitor has no area to capture.");

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        // Two unlocks in the same second would otherwise write the same path.
        lock (SaveGate)
        {
            path = Available(path);
            using var bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                // CaptureBlt is what includes a layered window. The popup is one (AllowsTransparency),
                // and a plain copy leaves it out of the picture it is supposed to be in.
                graphics.CopyFromScreen(
                    bounds.Left, bounds.Top, 0, 0, bounds.Size,
                    CopyPixelOperation.SourceCopy | CopyPixelOperation.CaptureBlt);
            }

            bitmap.Save(path, ImageFormat.Png);
        }
    }

    private static string Available(string path)
    {
        if (!File.Exists(path))
            return path;

        var directory = Path.GetDirectoryName(path) ?? "";
        var name = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        for (var i = 2; i < 100; i++)
        {
            var candidate = Path.Combine(directory, $"{name}_{i}{extension}");
            if (!File.Exists(candidate))
                return candidate;
        }

        return path;
    }
}
