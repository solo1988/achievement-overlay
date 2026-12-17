using System.Globalization;
using System.IO;

namespace AchievementOverlay;

/// <summary>
/// Which process the panel suspended, and the file that survives a crash. The native suspend is
/// outside this type: a test can prove the bookkeeping without touching a process.
/// </summary>
public sealed class GameFreezeLedger
{
    private int? _pid;

    public int? SuspendedPid => _pid;

    public int Suspends { get; private set; }

    public int Resumes { get; private set; }

    /// <summary>False when a process is already suspended, so a second call cannot unbalance the first.</summary>
    public bool TryMarkSuspended(int pid, string file)
    {
        if (_pid != null || pid <= 0)
            return false;

        _pid = pid;
        Suspends++;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file, pid.ToString(CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>The pid to resume, or null when nothing was suspended.</summary>
    public int? MarkResumed(string file)
    {
        if (_pid == null)
            return null;

        var pid = _pid.Value;
        _pid = null;
        Resumes++;
        TryDelete(file);
        return pid;
    }

    public static int? ReadCrashed(string file)
    {
        try
        {
            if (!File.Exists(file))
                return null;
            var text = File.ReadAllText(file).Trim();
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var pid) && pid > 0
                ? pid
                : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static void ClearCrashed(string file) => TryDelete(file);

    private static void TryDelete(string file)
    {
        try
        {
            if (File.Exists(file))
                File.Delete(file);
        }
        catch (IOException)
        {
            // The next start will try the pid again.
        }
    }
}

public static class GameFreeze
{
    public static readonly string[] SystemExes =
    [
        "explorer.exe", "csrss.exe", "smss.exe", "winlogon.exe", "dwm.exe", "sihost.exe",
        "shellexperiencehost.exe", "searchhost.exe", "startmenuexperiencehost.exe",
        "textinputhost.exe", "applicationframehost.exe", "system", "registry", "idle"
    ];

    public static bool ShouldFreeze(string? exePath, string ourExeName, IEnumerable<string> exclusions)
    {
        var name = Path.GetFileName(exePath ?? "");
        if (name.Length == 0)
            return false;
        if (name.Equals(ourExeName, StringComparison.OrdinalIgnoreCase))
            return false;
        if (SystemExes.Any(system => name.Equals(system, StringComparison.OrdinalIgnoreCase)))
            return false;
        foreach (var extra in exclusions)
        {
            var trimmed = extra.Trim();
            if (trimmed.Length == 0)
                continue;
            if (!trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                trimmed += ".exe";
            if (name.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    public static IEnumerable<string> ParseExclusions(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            yield break;
        foreach (var part in text.Split([';', ',', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = part.Trim();
            if (trimmed.Length > 0)
                yield return trimmed;
        }
    }
}
