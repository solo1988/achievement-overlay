using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace AchievementOverlay;

/// <summary>
/// A PNG of one monitor, taken once an achievement is fully obtained. Progress ticks are not
/// unlocks, and an achievement already on disk at startup is not one either.
/// </summary>
public static class UnlockScreenshot
{
    /// <summary>
    /// The popup's slide-in is 300 ms. Waiting past that is what puts the popup in the picture.
    /// </summary>
    public static readonly TimeSpan DelayAfterPopup = TimeSpan.FromMilliseconds(400);

    private const int SrcCopy = 0x00CC0020;
    private const int CaptureBlt = 0x40000000;
    private const uint RenderFullContent = 2;

    /// <summary>
    /// True only for the transition that makes an achievement earned. A progress increase leaves
    /// <paramref name="nowEarned"/> false, and the baseline recorded at startup is already earned.
    /// </summary>
    public static bool ShouldCapture(bool alreadyRecordedAsEarned, bool nowEarned)
        => nowEarned && !alreadyRecordedAsEarned;

    /// <summary>
    /// <c>Screenshots/&lt;appid&gt;/&lt;stamp&gt;_&lt;achievement&gt;.png</c>. The folder is the appid,
    /// not the game's title — two installs of one name must not share a directory, and a title
    /// that changes language must not start a second one.
    /// </summary>
    public static string FilePath(string root, string appId, string achievementName, DateTime localTime)
    {
        var folder = Path.Combine(root, Sanitize(appId, "game"));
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

    /// <summary>
    /// The newest PNG saved for this achievement. The stamp in the name is the order, and a second
    /// shot in the same second is the <c>_2</c> suffix <see cref="Save"/> adds. Names are tried in
    /// order, so a later language still finds the file written under the English name or the api name.
    /// </summary>
    public static string? FindNewest(string root, string appId, params string?[] names)
    {
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(appId))
            return null;

        var folder = Path.Combine(root, Sanitize(appId, "game"));
        if (!Directory.Exists(folder))
            return null;

        foreach (var name in names)
        {
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var found = NewestIn(folder, Sanitize(name, "achievement"));
            if (found != null)
                return found;
        }

        return null;
    }

    private static string? NewestIn(string folder, string stem)
    {
        string? best = null;
        var bestKey = "";
        foreach (var file in Directory.EnumerateFiles(folder, "*.png"))
        {
            if (!TryShotName(Path.GetFileName(file), stem, out var key))
                continue;
            if (string.CompareOrdinal(key, bestKey) > 0)
            {
                bestKey = key;
                best = file;
            }
        }

        return best;
    }

    private static bool TryShotName(string fileName, string stem, out string key)
    {
        key = "";
        if (fileName.Length < 24 || !fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            return false;
        if (fileName[4] != '-' || fileName[7] != '-' || fileName[10] != '_' || fileName[13] != '-' || fileName[16] != '-' || fileName[19] != '_')
            return false;

        var stamp = fileName[..19];
        var rest = fileName[20..^4];
        if (rest.Equals(stem, StringComparison.OrdinalIgnoreCase))
        {
            key = stamp + "_00";
            return true;
        }

        if (rest.Length > stem.Length + 1
            && rest.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(rest[(stem.Length + 1)..], out var suffix)
            && suffix >= 2)
        {
            key = stamp + "_" + suffix.ToString("00");
            return true;
        }

        return false;
    }

    /// <summary>
    /// The monitor to capture. An empty foreground (no game window, or no window at all) is the
    /// primary monitor, which is also where the popup lands in that case.
    /// </summary>
    public static Rectangle CaptureBounds(Rectangle? foregroundOrPopup, Rectangle primary)
    {
        if (foregroundOrPopup is { Width: > 0, Height: > 0 } chosen)
            return chosen;
        if (primary.Width > 0 && primary.Height > 0)
            return primary;
        return new Rectangle(0, 0, 800, 600);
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

    /// <summary>
    /// Writes a PNG of <paramref name="bounds"/>. Returns the path actually written.
    /// <paramref name="popupHwnd"/> is composited on top when the desktop copy cannot see a layered
    /// window. Failures are thrown so the caller can log them; the directory is created only as
    /// part of that write.
    /// </summary>
    public static string Save(string path, Rectangle bounds, IntPtr popupHwnd = default)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new ArgumentException($"The monitor has no area to capture ({bounds.Width}x{bounds.Height}).");

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        lock (SaveGate)
        {
            path = Available(path);
            using var bitmap = Capture(bounds, popupHwnd);
            bitmap.Save(path, ImageFormat.Png);
            return path;
        }
    }

    /// <summary>
    /// Copies the screen. <c>CAPTUREBLT</c> is what includes the popup — it is a layered window —
    /// but on a per-monitor DPI process that call returns "The handle is invalid" and used to be
    /// the whole capture, so the folder was created and the file never was. A failed or blank
    /// layered copy is retried without the flag, and the popup is drawn on top from its own window.
    /// </summary>
    private static Bitmap Capture(Rectangle bounds, IntPtr popupHwnd)
    {
        var screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero)
            throw new Win32Exception("GetDC(NULL) failed.");

        var memory = IntPtr.Zero;
        var bitmap = IntPtr.Zero;
        var previous = IntPtr.Zero;
        try
        {
            memory = CreateCompatibleDC(screen);
            if (memory == IntPtr.Zero)
                throw new Win32Exception("CreateCompatibleDC failed.");

            bitmap = CreateCompatibleBitmap(screen, bounds.Width, bounds.Height);
            if (bitmap == IntPtr.Zero)
                throw new Win32Exception("CreateCompatibleBitmap failed.");

            previous = SelectObject(memory, bitmap);

            var layered = BitBlt(
                memory, 0, 0, bounds.Width, bounds.Height,
                screen, bounds.Left, bounds.Top, SrcCopy | CaptureBlt);
            if (!layered)
            {
                var error = new Win32Exception();
                Logger.Warn($"Screen capture including layered windows failed ({error.NativeErrorCode}: {error.Message}). Capturing the desktop without them.");
            }
            else
            {
                // The bitmap has to leave the DC before it can be read. A failed CAPTUREBLT leaves
                // nothing worth reading — that is the call that used to abort the whole save.
                SelectObject(memory, previous);
                previous = IntPtr.Zero;
                var probed = CopyBitmap(bitmap);
                if (!IsBlank(probed))
                    return probed;

                probed.Dispose();
                Logger.Warn("Layered screen capture was blank. Capturing the desktop without layered windows.");
                previous = SelectObject(memory, bitmap);
            }

            if (!BitBlt(memory, 0, 0, bounds.Width, bounds.Height, screen, bounds.Left, bounds.Top, SrcCopy))
                throw new Win32Exception();
            if (popupHwnd != IntPtr.Zero)
                DrawPopup(memory, bounds, popupHwnd);

            SelectObject(memory, previous);
            previous = IntPtr.Zero;
            return CopyBitmap(bitmap);
        }
        finally
        {
            if (previous != IntPtr.Zero && memory != IntPtr.Zero)
                SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero)
                DeleteObject(bitmap);
            if (memory != IntPtr.Zero)
                DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    private static void DrawPopup(IntPtr destination, Rectangle screen, IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var rect))
        {
            Logger.Warn($"Could not read the popup rectangle: {new Win32Exception().Message}");
            return;
        }

        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
        {
            Logger.Warn("The popup has no area to draw into the screenshot.");
            return;
        }

        var memory = CreateCompatibleDC(destination);
        var bitmap = CreateCompatibleBitmap(destination, width, height);
        var previous = SelectObject(memory, bitmap);
        try
        {
            if (memory == IntPtr.Zero || bitmap == IntPtr.Zero || !PrintWindow(hwnd, memory, RenderFullContent))
            {
                Logger.Warn($"Could not copy the popup into the screenshot: {new Win32Exception().Message}");
                return;
            }

            var x = rect.Left - screen.Left;
            var y = rect.Top - screen.Top;
            if (!BitBlt(destination, x, y, width, height, memory, 0, 0, SrcCopy))
                Logger.Warn($"Could not composite the popup: {new Win32Exception().Message}");
        }
        finally
        {
            if (previous != IntPtr.Zero)
                SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero)
                DeleteObject(bitmap);
            if (memory != IntPtr.Zero)
                DeleteDC(memory);
        }
    }

    private static Bitmap CopyBitmap(IntPtr hbitmap)
    {
        // FromHbitmap keeps the GDI handle. Copy the pixels out before that handle is deleted.
        using var raw = Image.FromHbitmap(hbitmap);
        var copy = new Bitmap(raw.Width, raw.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(copy))
            graphics.DrawImage(raw, 0, 0, raw.Width, raw.Height);
        return copy;
    }

    /// <summary>
    /// A failed layered capture is a solid black bitmap. A real desktop is not black in every corner.
    /// </summary>
    private static bool IsBlank(Image image)
    {
        using var bitmap = new Bitmap(image);
        var samples = new[]
        {
            new Point(bitmap.Width / 2, bitmap.Height / 2),
            new Point(Math.Min(8, bitmap.Width - 1), Math.Min(8, bitmap.Height - 1)),
            new Point(Math.Max(0, bitmap.Width - 9), Math.Min(8, bitmap.Height - 1)),
            new Point(Math.Min(8, bitmap.Width - 1), Math.Max(0, bitmap.Height - 9)),
            new Point(Math.Max(0, bitmap.Width - 9), Math.Max(0, bitmap.Height - 9))
        };
        foreach (var point in samples)
        {
            if (point.X < 0 || point.Y < 0)
                continue;
            var color = bitmap.GetPixel(point.X, point.Y);
            if (color.R != 0 || color.G != 0 || color.B != 0)
                return false;
        }

        return true;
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

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool BitBlt(IntPtr hdcDest, int x, int y, int width, int height, IntPtr hdcSrc, int xSrc, int ySrc, int rop);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
