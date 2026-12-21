using System.Diagnostics;
using System.IO;

namespace AchievementOverlay;

/// <summary>Resolves a game executable, records launches, and starts the process.</summary>
public sealed class OverlayLauncher
{
    private readonly AppConfig _config;
    private readonly LaunchHistory _history;
    private readonly Func<IReadOnlyList<GameInfo>> _games;
    private readonly Dictionary<string, string?> _scanned = new(StringComparer.Ordinal);

    public OverlayLauncher(AppConfig config, LaunchHistory history, Func<IReadOnlyList<GameInfo>> games)
    {
        _config = config;
        _history = history;
        _games = games;
    }

    public LaunchHistory History => _history;

    public string? ResolveExe(string appId, string gameName)
    {
        var stored = _config.GameExecutable(appId);
        if (GameExecutableFinder.IsLaunchablePath(stored) && File.Exists(stored))
            return stored;

        if (_scanned.TryGetValue(appId, out var cached))
            return cached;

        var info = _games().FirstOrDefault(game => string.Equals(game.AppId, appId, StringComparison.Ordinal));
        if (info != null && GameExecutableFinder.IsGeneratorPath(info.MetadataPath))
        {
            _scanned[appId] = null;
            return null;
        }

        var root = info == null ? null : RunningGame.InstallRoot(info.GameName, info.MetadataPath);
        var found = GameExecutableFinder.Find(root, string.IsNullOrWhiteSpace(gameName) ? info?.GameName : gameName);
        _scanned[appId] = found;
        return found;
    }

    public bool HasExe(string appId, string gameName) => !string.IsNullOrEmpty(ResolveExe(appId, gameName));

    public bool HasManualExe(string appId)
    {
        var stored = _config.GameExecutable(appId);
        return GameExecutableFinder.IsLaunchablePath(stored) && File.Exists(stored);
    }

    public void RememberRunning(string appId, string exePath)
    {
        if (string.IsNullOrWhiteSpace(appId) || !GameExecutableFinder.IsLaunchablePath(exePath) || !File.Exists(exePath))
            return;
        if (HasManualExe(appId))
            return;
        _config.SetGameExecutable(appId, exePath);
        _scanned[appId] = exePath;
    }

    public void SetManualExe(string appId, string exePath)
    {
        if (!GameExecutableFinder.IsLaunchablePath(exePath))
            return;
        _config.SetGameExecutable(appId, exePath);
        _scanned[appId] = exePath;
    }

    public static ProcessStartInfo LaunchStartInfo(string targetPath) => new()
    {
        FileName = targetPath,
        UseShellExecute = true,
        WorkingDirectory = Path.GetDirectoryName(targetPath) ?? ""
    };

    public void ClearManualExe(string appId)
    {
        _config.ClearGameExecutable(appId);
        _scanned.Remove(appId);
    }

    public bool Launch(string appId, string gameName)
    {
        var exe = ResolveExe(appId, gameName);
        if (string.IsNullOrEmpty(exe) || !GameExecutableFinder.IsLaunchablePath(exe) || !File.Exists(exe))
            return false;

        try
        {
            Process.Start(LaunchStartInfo(exe));
            _history.RecordLaunch(appId, DateTime.UtcNow);
            return true;
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not launch '{exe}': {ex.Message}");
            return false;
        }
    }
}
