using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;
using AchievementOverlay.GbeConfig;
using AchievementOverlay.GbeOverlay;

namespace AchievementOverlay;

/// <summary>
/// WinForms application context that manages the system tray icon, context menu,
/// and wires together all components (AchievementWatcher, GameCache, NotificationQueue).
/// </summary>
public sealed class TrayApplicationContext : ApplicationContext
{
    private const int RecentHotkeyId = 1;
    private const int GameAchievementsHotkeyId = 2;
    private const int AllGamesHotkeyId = 3;

    private readonly AppConfig _config = null!;
    private readonly GameCache _gameCache = null!;
    private readonly NotificationQueue _notificationQueue = null!;
    private readonly UnlockSoundPlayer _soundPlayer = null!;
    private readonly AchievementHistory _achievementHistory = null!;
    private readonly RecentAchievementsDisplay _recentDisplay = null!;
    private readonly NotifyIcon _trayIcon = null!;
    private readonly ToolStripMenuItem _recentItem = null!;
    private readonly ToolStripMenuItem _gameItem = null!;
    private readonly ToolStripMenuItem _allGamesItem = null!;
    private readonly ToolStripMenuItem _refreshGamesItem = null!;
    private readonly ToolStripMenuItem _pauseItem = null!;

    // Rebuilt in place when the settings dialog changes the paths they watch / the keys they bind.
    private AchievementWatcher _watcher = null!;
    private AchievementSyncService? _sync;
    private GlobalHotkey? _hotkey;
    private GlobalHotkey? _gameHotkey;
    private GlobalHotkey? _allGamesHotkey;
    private GlobalHotkey? _panelHotkey;
    private OverlayController? _panel;
    private LaunchHistory? _launchHistory;
    private OverlayLauncher? _launcher;
    private const int PanelHotkeyId = 4;
    private GameAchievementsWindow? _gameWindow;
    private AllGamesWindow? _allGamesWindow;

    // Written from the watcher thread, read when a hotkey asks which game was active.
    private volatile string? _lastActiveAppId;
    private readonly SteamGameNameCache _gameNames = new(SteamGameNameCache.DefaultPath);

    private Icon? _activeIcon;
    private Icon? _pausedIcon;
    private AddGameForm? _addGameForm;
    private SettingsWindow? _settingsWindow;
    private DiagnosticReportWindow? _reportWindow;
    private bool _startWithWindowsEnabled;
    private bool _disposed;

    // Appids already evaluated for the synthetic "tracking configured" notification this session,
    // guarding against a double-fire from the startup scan and a live folder-creation event.
    private readonly HashSet<string> _trackingNotified = new();

    public TrayApplicationContext()
    {
        Logger.Init();

        Logger.Info($"Achievement Overlay: {AppUtilities.VersionLabel}");

        try
        {
            _config = new AppConfig();
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException)
        {
            Logger.Error($"Config error: '{AppConfig.ConfigFilePath}': {ex.Message}");
            var heading = ex is FileNotFoundException ? UiText.T("Config file not found") : UiText.T("Config file is invalid");
            var detail = ex switch
            {
                FileNotFoundException => UiText.T("Expected config.json next to the executable."),
                JsonException je => je.Message.Split('.')[0] + ".",
                InvalidOperationException ioe => ioe.Message.Replace("Invalid config: ", ""),
                _ => UiText.T("Check log file for more details.")
            };
            ShowConfigError(heading, detail);
            return;
        }
        Logger.Info($"Config: gamesPaths='{string.Join(";", _config.GamesPaths)}', gseSavesPaths='{string.Join(";", _config.GseSavesPaths)}', language={_config.Language}, soundEnabled={_config.SoundEnabled}, soundPath='{_config.SoundPath}', displayDuration={_config.DisplayDuration}, useGameOverlaySettings={_config.UseGameOverlaySettings}, showProgressNotifications={_config.ShowProgressNotifications}, recentAchievementsShortcut={_config.RecentAchievementsShortcut}, recentAchievementsCount={_config.RecentAchievementsCount}");
        Logger.Info($"Lists: currentGame='{_config.GameAchievementsShortcut}', allGames='{_config.AllGamesShortcut}'; remoteSync={_config.RemoteSyncEnabled}, offsetHours={_config.RemoteSyncTimeOffsetHours}");

        _gameCache = new GameCache(_config);
        _gameCache.ScanAll();
        foreach (var game in _gameCache.GetAll())
            Logger.Info($"  {game.GameName}, appid={game.AppId}, path='{game.MetadataPath}'");
        _ = PrefetchGameNamesAsync();

        _soundPlayer = new UnlockSoundPlayer();
        _notificationQueue = new NotificationQueue(
            _gameCache,
            _config,
            _soundPlayer,
            overlayReader: new GbeOverlaySettingsReader(),
            schemas: AchievementSchemaCache.Default,
            captureUnlockScreenshots: true);
        RememberSchemas();

        var validSavesPaths = WatchableGseSavesPaths();
        if (validSavesPaths.Length == 0)
        {
            ShowConfigError(UiText.T("Config file is invalid"), UiText.T("No valid 'gseSavesPaths' directories found."));
            return;
        }

        // An empty cache is no longer fatal: a game whose unlock file describes its own
        // achievements needs no steam_settings/ and no 'gamesPaths' entry, and exiting here would
        // hit exactly the user who has installed the overlay but not yet run the game — the one
        // case the folder watcher exists to catch.
        if (_gameCache.GetAll().Count == 0)
            Logger.Warn("No games with achievement metadata found under 'gamesPaths' — only games whose unlock file carries its own achievement names will be tracked.");

        // Before the watcher starts, so an unlock that lands during startup still has somewhere to go.
        _sync = new AchievementSyncService(
            () => new AchievementSyncSettings(
                _config.RemoteSyncEnabled,
                _config.RemoteSyncEndpoint,
                _config.RemoteSyncUserId,
                _config.RemoteSyncTimeOffsetHours),
            new HttpAchievementSyncTransport(),
            AchievementSyncService.DefaultStorePath);
        _sync.Start();

        StrategeTipService.Current = new StrategeTipService(
            new StrategeTipCache(StrategeTipCache.DefaultRoot),
            handler: null,
            delay: null,
            () => _config.LoadStrategeTips,
            () => StrategeSources.From(_config.GetCurrent()));
        _watcher = CreateWatcher(validSavesPaths);

        NotifyTrackingConfiguredForExistingFolders();

        _achievementHistory = new AchievementHistory(_config, _gameCache, AchievementSchemaCache.Default);
        _recentDisplay = new RecentAchievementsDisplay(_achievementHistory, _config, _soundPlayer);
        _startWithWindowsEnabled = GetStartWithWindows();

        _activeIcon = AppUtilities.LoadOrCreateIcon(false);
        _pausedIcon = AppUtilities.LoadOrCreateIcon(true);

        UiText.SetLanguage(_config.UiLanguage);
        _pauseItem = new ToolStripMenuItem("Pause notifications")
        {
            CheckOnClick = true,
            Checked = false
        };
        _pauseItem.CheckedChanged += (_, _) =>
        {
            _notificationQueue.IsPaused = _pauseItem.Checked;
            _trayIcon!.Icon = _pauseItem.Checked ? _pausedIcon! : _activeIcon!;
            Logger.Info($"Notifications paused: {_pauseItem.Checked}");
        };

        _recentItem = new ToolStripMenuItem(UiText.T("Show recent achievements"));
        _recentItem.Click += (_, _) => _recentDisplay.Toggle();

        _gameItem = new ToolStripMenuItem(UiText.T("Current game achievements"));
        _gameItem.Click += (_, _) => ToggleGameAchievements();

        _allGamesItem = new ToolStripMenuItem(UiText.T("All games"));
        _allGamesItem.Click += (_, _) => ToggleAllGames();

        _launchHistory = new LaunchHistory(LaunchHistory.DefaultPath);
        _launcher = new OverlayLauncher(_config, _launchHistory, () => _gameCache.GetAll().ToList());
        var store = new SteamStoreDetailsCache(
            Path.Combine(AppContext.BaseDirectory, "cache"),
            new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(15) });
        _panel = new OverlayController(
            _config,
            LoadPanelGames,
            DetectPanelGame,
            RefreshPanelNamesAsync,
            () => AppUtilities.GetForegroundProcessPath(),
            _launcher,
            store);
        RebuildHotkeys();
        ScheduleOverlayStartup();

        var addGameItem = new ToolStripMenuItem(UiText.T("Add game…"));
        addGameItem.Click += (_, _) => OpenAddGameDialog();

        _refreshGamesItem = new ToolStripMenuItem(UiText.T("Refresh games"));
        _refreshGamesItem.Click += async (_, _) => await RefreshGamesAsync();

        var settingsItem = new ToolStripMenuItem(UiText.T("Settings…"));
        settingsItem.Click += (_, _) => OpenSettingsDialog();

        var reportItem = new ToolStripMenuItem(UiText.T("Report a problem…"));
        reportItem.Click += (_, _) => OpenDiagnosticReport();

        var openConfigItem = new ToolStripMenuItem(UiText.T("Open config/logs location"));
        openConfigItem.Click += (_, _) =>
        {
            if (File.Exists(AppConfig.ConfigFilePath))
                Process.Start("explorer.exe", $"/select,\"{AppConfig.ConfigFilePath}\"");
            else
                Process.Start("explorer.exe", AppContext.BaseDirectory);
        };

        var exitItem = new ToolStripMenuItem(UiText.T("Exit"));
        _pauseItem.Text = UiText.T("Pause notifications");
        exitItem.Click += (_, _) => ExitApplication();

        _trayIcon = new NotifyIcon
        {
            Icon = _activeIcon,
            Text = "Achievement Overlay",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip()
        };

        _trayIcon.ContextMenuStrip.Items.AddRange(new ToolStripItem[]
        {
            _recentItem,
            _gameItem,
            _allGamesItem,
            new ToolStripSeparator(),
            _refreshGamesItem,
            addGameItem,
            new ToolStripSeparator(),
            _pauseItem,
            new ToolStripSeparator(),
            settingsItem,
            openConfigItem,
            reportItem,
            new ToolStripSeparator(),
            exitItem
        });

        Logger.Info("Achievement Overlay started.");
    }

    private void ScheduleOverlayStartup()
    {
        if (!_config.OpenOverlayOnStartup)
            return;

        var timer = new System.Windows.Forms.Timer { Interval = 1500 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            timer.Dispose();
            _panel?.OpenIfClosed();
        };
        timer.Start();
    }

    /// <summary>
    /// Every language the installed games actually carry achievement text in, so the settings dialog
    /// can offer those rather than Steam's full list — most of which would only ever fall back to
    /// english for this user's games. Both sources of display text are read, because a game tracked
    /// through a self-describing unlock file has no schema to contribute and would otherwise have
    /// its languages go unoffered.
    /// </summary>
    private IReadOnlyCollection<string> AvailableLanguages()
    {
        var languages = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var game in _gameCache.GetAll())
        {
            var definitions = GameCache.LoadDefinitions(game);
            if (definitions != null)
                languages.UnionWith(AchievementMetadata.CollectLanguages(definitions));
        }

        foreach (var appId in _watcher.GetExistingAppIdFolders())
        {
            var states = ReadUnlockStates(appId, out _);
            if (states != null)
                languages.UnionWith(AchievementMetadata.CollectLanguages(states.Values));
        }

        return languages;
    }

    /// <summary>
    /// Copies each installed game's schema into the cache beside the exe. Doing it at every scan
    /// means a folder deleted later still has names, descriptions and both icons.
    /// </summary>
    private void RememberSchemas()
    {
        foreach (var game in _gameCache.GetAll())
            AchievementSchemas.For(game.AppId, game, AchievementSchemaCache.Default);
    }

    /// <summary>The configured GSE Saves paths that actually exist, warning about the ones that don't.</summary>
    private string[] ValidGseSavesPaths() =>
        _config.GseSavesPaths.Where(p => { if (Directory.Exists(p)) return true; Logger.Warn($"GSE Saves path does not exist: '{p}'"); return false; }).ToArray();

    /// <summary>
    /// Paths the watcher can cover. A root that does not exist yet is still included when some
    /// parent directory does, so the watcher can attach once the emulator creates it.
    /// </summary>
    private string[] WatchableGseSavesPaths() =>
        _config.GseSavesPaths.Where(p => !string.IsNullOrWhiteSpace(p)
            && (Directory.Exists(p) || AchievementWatcher.NearestExistingAncestor(p) != null)).ToArray();

    private AchievementWatcher CreateWatcher(string[] gseSavesPaths)
    {
        var watcher = new AchievementWatcher(gseSavesPaths);
        watcher.NewAchievement += OnNewAchievement;
        watcher.AchievementProgress += OnAchievementProgress;
        watcher.GameFolderObserved += OnGameFolderObserved;
        watcher.Start();
        return watcher;
    }

    private void OnNewAchievement(object? sender, NewAchievementEventArgs e)
    {
        NoteActive(e.AppId);
        try
        {
            _notificationQueue.Enqueue(e);
        }
        finally
        {
            // After the popup is queued, and it must not wait on the network. A throw from the
            // queue still leaves the unlock recorded for a later send.
            _sync?.NotifyUnlocked(e.AppId, e.AchievementName, e.EarnedTime);
        }
    }

    private void OnAchievementProgress(object? sender, AchievementProgressEventArgs e)
    {
        NoteActive(e.AppId);
        _notificationQueue.EnqueueProgress(e);
    }

    private void OnGameFolderObserved(object? sender, GameFolderObservedEventArgs e)
    {
        NoteActive(e.AppId);
        TryNotifyTrackingConfigured(e.AppId, e.States);
    }

    private void NoteActive(string? appId)
    {
        if (string.IsNullOrEmpty(appId))
            return;
        _lastActiveAppId = appId;
        _launchHistory?.RecordLaunch(appId, DateTime.UtcNow);
    }

    /// <summary>
    /// Evaluates every already-existing GSE Saves folder for the synthetic "tracking configured"
    /// notification. Runs at startup (for games configured and run before this app started), and
    /// again after a game is added — a game configured mid-session may already have a folder from
    /// an earlier run, so its folder-creation event has been and gone.
    /// </summary>
    private void NotifyTrackingConfiguredForExistingFolders()
    {
        foreach (var appId in _watcher.GetExistingAppIdFolders())
            TryNotifyTrackingConfigured(appId, states: null);
    }

    /// <summary>
    /// Shows the synthetic "Achievement tracking configured" notification for a game the first time
    /// its GSE Saves folder is seen — once per game (persisted), and only while it has zero earned
    /// achievements (so it never competes with a real first unlock).
    /// A game qualifies either by being configured under 'gamesPaths' or by having an unlock file
    /// that describes its own achievements. Pass <paramref name="states"/> when they have already
    /// been read, so a file the emulator may still hold open is not read twice.
    /// </summary>
    private void TryNotifyTrackingConfigured(string appId, Dictionary<string, AchievementUnlockState>? states)
    {
        if (string.IsNullOrEmpty(appId))
            return;

        lock (_trackingNotified)
        {
            if (_trackingNotified.Contains(appId))
                return;

            var shown = _config.GetCurrent().TrackingConfigured ?? new Dictionary<string, long>();
            if (shown.ContainsKey(appId))
            {
                _trackingNotified.Add(appId);
                return;
            }

            states ??= ReadUnlockStates(appId, out _);
            var game = _gameCache.LookupCached(appId);
            var gameKnown = game != null || (states != null && AchievementMetadata.IsSelfDescribing(states));

            // Leave unqualified folders unguarded so they can be re-evaluated if the game becomes
            // configured, or starts describing itself, later this session.
            if (!gameKnown)
                return;

            if (!TrackingConfirmation.ShouldNotify(gameKnown: true, alreadyShown: false, CountEarnedAchievements(appId, states)))
                return;

            var gameName = game?.GameName ?? appId;
            _trackingNotified.Add(appId);
            _notificationQueue.EnqueueSynthetic(
                appId,
                TrackingConfirmation.Title,
                TrackingConfirmation.Description(gameName),
                EmbeddedAssets.GetTrackingConfiguredIconPath());
            var updated = new Dictionary<string, long>(shown) { [appId] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
            _config.UpdateConfigValue(nameof(SettingsData.TrackingConfigured), updated);
            Logger.Info($"Showed 'tracking configured' for appid {appId} ({gameName}).");
        }
    }

    /// <summary>
    /// Counts earned achievements for a game. Returns 0 if no unlock file exists yet (the common
    /// case at folder-creation time), and null if a file exists but could not be read or parsed —
    /// a file locked mid-write by the emulator must not be reported as "no achievements earned yet".
    /// </summary>
    private int? CountEarnedAchievements(string appId, Dictionary<string, AchievementUnlockState>? states)
    {
        if (states == null)
        {
            states = ReadUnlockStates(appId, out var unreadable);
            if (states == null)
                return unreadable ? null : 0;
        }

        return states.Values.Count(s => s.Earned);
    }

    /// <summary>
    /// Reads a game's unlock states from the first GSE Saves path that has the file. Returns null
    /// when no file exists (<paramref name="unreadable"/> false) or none could be read (true).
    /// </summary>
    private Dictionary<string, AchievementUnlockState>? ReadUnlockStates(string appId, out bool unreadable)
    {
        unreadable = false;

        foreach (var gseSavesPath in _config.GseSavesPaths)
        {
            var file = Path.Combine(gseSavesPath, appId, "achievements.json");
            if (!File.Exists(file))
                continue;

            try
            {
                return AchievementMetadata.ParseUnlockStates(File.ReadAllText(file));
            }
            catch (Exception ex)
            {
                Logger.Warn($"Could not read achievements for appid {appId}: {ex.Message}");
                unreadable = true;
            }
        }

        return null;
    }

    private void OpenAddGameDialog()
    {
        if (_addGameForm != null)
        {
            _addGameForm.Activate();
            return;
        }

        _addGameForm = new AddGameForm(_config, RegisterNewGame);
        try
        {
            _addGameForm.ShowDialog();
        }
        finally
        {
            _addGameForm.Dispose();
            _addGameForm = null;
        }
    }

    /// <summary>
    /// Re-reads the configured game folders while the app keeps running. The scan itself runs off
    /// the tray thread; the schema cache and tracking check are updated once it finishes.
    /// </summary>
    private async Task RefreshGamesAsync()
    {
        _refreshGamesItem.Enabled = false;
        try
        {
            var before = _gameCache.GetAll()
                .Select(game => game.AppId)
                .ToHashSet(StringComparer.Ordinal);

            await Task.Run(() => _gameCache.ScanAll()).ConfigureAwait(true);
            if (_disposed)
                return;

            RememberSchemas();
            NotifyTrackingConfiguredForExistingFolders();
            var after = _gameCache.GetAll();
            var added = after.Count(game => !before.Contains(game.AppId));
            Logger.Info($"Game cache refreshed manually: {after.Count} game(s), {added} new.");
            _ = PrefetchGameNamesAsync();

            _trayIcon?.ShowBalloonTip(
                3000,
                "Achievement Overlay",
                string.Format(UiText.T("Game list refreshed. Found: {0}, new: {1}."), after.Count, added),
                ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            Logger.Error($"Refresh games failed: {ex}");
            MessageBox.Show(
                UiText.T("Could not refresh the game list — see overlay.log."),
                "Achievement Overlay",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
        finally
        {
            _refreshGamesItem.Enabled = true;
        }
    }

    /// <summary>
    /// Called after a game is configured: ensures its folder is covered by gamesPaths,
    /// then rescans so the overlay tracks it without a restart.
    /// </summary>
    private void RegisterNewGame(string gameDir)
    {
        var rootToAdd = GamesPathPlanner.PlanRootToAdd(_config.GamesPaths, gameDir);
        if (rootToAdd != null)
        {
            var raw = _config.GetCurrent().GamesPaths;
            var newRaw = string.IsNullOrWhiteSpace(raw) ? rootToAdd : raw.TrimEnd(';') + ";" + rootToAdd;
            _config.UpdateConfigValue(nameof(SettingsData.GamesPaths), newRaw);
            Logger.Info($"Added games path '{rootToAdd}' to config.");
        }

        _gameCache.ScanAll();
        RememberSchemas();
        _watcher.ReseedAll();
        Logger.Info($"Game cache now has {_gameCache.GetAll().Count} game(s) after Add game.");

        // This is the re-evaluation that TryNotifyTrackingConfigured leaves unguarded games for.
        NotifyTrackingConfiguredForExistingFolders();
    }

    /// <summary>
    /// Opens the per-game diagnostic report for review. The list is drawn from the game cache
    /// <em>and</em> the GSE Saves folders, because a game tracked only through a self-describing
    /// unlock file has no cache entry — and that is the configuration most likely to be reported.
    /// </summary>
    private void OpenDiagnosticReport()
    {
        if (_reportWindow != null)
        {
            _reportWindow.Activate();
            return;
        }

        var choices = new List<DiagnosticGameChoice>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var game in _gameCache.GetAll())
        {
            if (seen.Add(game.AppId))
                choices.Add(new DiagnosticGameChoice { AppId = game.AppId, Game = game });
        }

        foreach (var appId in _watcher.GetExistingAppIdFolders())
        {
            // GBE keeps its own 'settings' folder alongside the per-appid ones; an appid is digits.
            if (appId.Length > 0 && appId.All(char.IsAsciiDigit) && seen.Add(appId))
                choices.Add(new DiagnosticGameChoice { AppId = appId, Game = _gameCache.LookupCached(appId) });
        }

        choices.Sort((a, b) => string.Compare(a.ToString(), b.ToString(), StringComparison.CurrentCultureIgnoreCase));

        // Constructed fresh every time: ShowDialog on a closed WPF Window throws, so the instance
        // cannot be cached across opens. A Window is not IDisposable either, so the finally only says
        // "nothing is open now", exactly as the settings window's does.
        _reportWindow = new DiagnosticReportWindow(choices, _config.GseSavesPaths, _config.GamesPaths);
        try
        {
            _reportWindow.ShowDialog();
        }
        finally
        {
            _reportWindow = null;
        }
    }

    private void OpenSettingsDialog()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }

        // A registered hotkey wins over the focused window system-wide — that is the point of
        // RegisterHotKey — so while it is live the shortcut field can never see the combination
        // already configured: pressing it opens that list instead of being recorded. Suspend every
        // list hotkey for the dialog's lifetime and re-register whatever config ends up holding.
        SuspendHotkeys();
        _recentDisplay.Dismiss(); // it may be on screen from exactly that misfire
        CloseLists();

        SettingsResult? result = null;
        try
        {
            _settingsWindow = new SettingsWindow(_config, _startWithWindowsEnabled, AvailableLanguages(), _soundPlayer);
            if (_settingsWindow.ShowDialog() == true)
                result = _settingsWindow.Result;
            if (result != null)
                ApplySettings(result);
        }
        catch (Exception ex)
        {
            Logger.Error($"Could not open Settings: {ex}");
        }
        finally
        {
            _settingsWindow = null;
            RebuildHotkeys(); // after a cancel, or a crash, this re-registers the unchanged value
        }

        if (result != null)
            WarnIfShortcutsUnavailable(result.ChangedSettings);
    }

    /// <summary>
    /// Says so when a shortcut the user just picked could not be registered, which in practice means
    /// another application already owns it. The dialog accepts any combination the keyboard can
    /// produce, so without this the field looks saved and silently does nothing.
    /// </summary>
    private void WarnIfShortcutsUnavailable(IReadOnlyDictionary<string, object?> changed)
    {
        WarnOne(changed, nameof(SettingsData.RecentAchievementsShortcut), _config.RecentAchievementsShortcut, _hotkey, UiText.T("the recent achievements panel"));
        WarnOne(changed, nameof(SettingsData.GameAchievementsShortcut), _config.GameAchievementsShortcut, _gameHotkey, UiText.T("the current-game list"));
        WarnOne(changed, nameof(SettingsData.AllGamesShortcut), _config.AllGamesShortcut, _allGamesHotkey, UiText.T("the all-games window"));
        WarnOne(changed, nameof(SettingsData.PanelShortcut), _config.PanelShortcut, _panelHotkey, UiText.T("the gamepad panel"));
    }

    private static void WarnOne(
        IReadOnlyDictionary<string, object?> changed, string property, string shortcut, GlobalHotkey? hotkey, string what)
    {
        if (!changed.ContainsKey(property) || string.IsNullOrWhiteSpace(shortcut) || hotkey == null || hotkey.IsRegistered)
            return;

        var pattern = UiText.T("'{shortcut}' is already in use by another application, so it won't open {what}.\r\n\r\nPick a different combination in Settings, or use the tray menu.");
        MessageBox.Show(
            pattern.Replace("{shortcut}", shortcut).Replace("{what}", what),
            "Achievement Overlay", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    /// <summary>
    /// Persists what the settings dialog changed and re-wires whatever binds a changed value at
    /// startup, so nothing here needs a restart. Values read live on every use — the sound, the
    /// display duration, the language, the recent count — need no work beyond the write.
    /// </summary>
    private void ApplySettings(SettingsResult result)
    {
        if (result.ChangedSettings.Count > 0)
        {
            _config.UpdateConfigValues(result.ChangedSettings);
            Logger.Info($"Settings saved: {string.Join(", ", result.ChangedSettings.Keys)}");
        }

        if (result.StartWithWindows != _startWithWindowsEnabled)
            ApplyStartWithWindows(result.StartWithWindows);

        if (_config.GamepadPanelEnabled)
            _panel?.StartPolling();

        // The shortcuts need no work here: OpenSettingsDialog suspends them for the dialog's
        // lifetime and re-registers from config on the way out, which covers a changed value too.
        var gamesPathsChanged = result.ChangedSettings.ContainsKey(nameof(SettingsData.GamesPaths));
        var savesPathsChanged = result.ChangedSettings.ContainsKey(nameof(SettingsData.GseSavesPaths));

        if (gamesPathsChanged)
        {
            _gameCache.ScanAll();
            RememberSchemas();
            Logger.Info($"Game cache now has {_gameCache.GetAll().Count} game(s) after the games paths changed.");
        }

        if (savesPathsChanged)
            RebuildWatcher();
        else if (gamesPathsChanged)
            _watcher.ReseedAll();

        if (gamesPathsChanged || savesPathsChanged)
            NotifyTrackingConfiguredForExistingFolders();
    }

    /// <summary>
    /// Rebuilds the watcher over the current 'gseSavesPaths'. It binds its paths at construction, so
    /// a path change needs a fresh instance; Start() re-seeds every unlock already on disk, so the
    /// new paths' backlog is recorded rather than replayed as a burst of notifications.
    /// </summary>
    private void RebuildWatcher()
    {
        var validSavesPaths = WatchableGseSavesPaths();
        if (validSavesPaths.Length == 0)
        {
            // The dialog refuses to save this, so it means the folders went away in between.
            Logger.Warn("No valid 'gseSavesPaths' directories — keeping the previous watcher.");
            return;
        }

        _watcher.NewAchievement -= OnNewAchievement;
        _watcher.AchievementProgress -= OnAchievementProgress;
        _watcher.GameFolderObserved -= OnGameFolderObserved;
        _watcher.Dispose();
        _watcher = CreateWatcher(validSavesPaths);
    }

    /// <summary>
    /// Re-registers the global shortcuts and syncs the tray items' shortcut hints. An unregistrable
    /// combination (invalid, or already taken by another app) leaves the tray item as the way in.
    /// </summary>
    private void RebuildHotkeys()
    {
        SuspendHotkeys();
        _hotkey = Register(_recentItem, RecentHotkeyId, _config.RecentAchievementsShortcut, () => _recentDisplay.Toggle());
        _gameHotkey = Register(_gameItem, GameAchievementsHotkeyId, _config.GameAchievementsShortcut, ToggleGameAchievements);
        _allGamesHotkey = Register(_allGamesItem, AllGamesHotkeyId, _config.AllGamesShortcut, ToggleAllGames);
        _panelHotkey?.Dispose();
        _panelHotkey = new GlobalHotkey(PanelHotkeyId, _config.PanelShortcut ?? "", () => _panel?.Toggle());
    }

    private void SuspendHotkeys()
    {
        _hotkey?.Dispose();
        _hotkey = null;
        _gameHotkey?.Dispose();
        _gameHotkey = null;
        _allGamesHotkey?.Dispose();
        _allGamesHotkey = null;
        _panelHotkey?.Dispose();
        _panelHotkey = null;
    }

    private static GlobalHotkey Register(ToolStripMenuItem item, int id, string shortcut, Action onPressed)
    {
        var hotkey = new GlobalHotkey(id, shortcut, onPressed);
        item.ShortcutKeyDisplayString = hotkey.IsRegistered ? shortcut : "";
        if (!hotkey.IsRegistered && !string.IsNullOrWhiteSpace(shortcut))
            Logger.Warn($"Could not register hotkey '{shortcut}' — use the tray menu instead");
        return hotkey;
    }

    private void CloseLists()
    {
        try { _gameWindow?.Close(); }
        catch (InvalidOperationException) { _gameWindow = null; }

        try { _allGamesWindow?.Close(); }
        catch (InvalidOperationException) { _allGamesWindow = null; }
    }

    private void ToggleGameAchievements()
    {
        if (_gameWindow != null)
        {
            try { _gameWindow.Close(); }
            catch (InvalidOperationException) { _gameWindow = null; }
            return;
        }

        try
        {
            var choice = DetectRunningGame();
            GameAchievementList? list = null;
            if (choice.AppId != null)
            {
                list = AchievementLibrary.LoadOne(
                    choice.AppId, _gameCache.GetAll(), _config.GseSavesPaths, _config.Language, AchievementSchemaCache.Default);
                if (list != null)
                    list = list.WithName(_gameNames.Resolve(list.AppId, list.GameName));
            }

            Logger.Info(choice.AppId == null
                ? "Current game: no match"
                : $"Current game: appid={choice.AppId}, how={choice.How}, achievements={list?.TotalCount ?? 0}");

            var window = new GameAchievementsWindow(
                list,
                choice.How,
                _config.GameAchievementsShortcut,
                _config.StrategeGameUrl,
                _config.SetStrategeGameUrl,
                _config.ScreenshotDirectory,
                _config.LinkTemplates,
                _config.UsefulGameUrls,
                _config.SetUsefulGameUrl);
            window.PlaceOver(AppUtilities.GetForegroundWindowRect());
            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_gameWindow, window))
                    _gameWindow = null;
            };
            _gameWindow = window;
            WpfWindowHost.ShowModeless(window);
            if (choice.AppId != null)
                _ = RefreshGameNameAsync(window, choice.AppId);
        }
        catch (Exception ex)
        {
            Logger.Error($"Could not open the current-game list: {ex.Message}");
            _gameWindow = null;
        }
    }

    private IReadOnlyList<GameAchievementList> LoadPanelGames()
        => SteamStoreNames.Apply(
            AchievementLibrary.Load(_gameCache.GetAll(), _config.GseSavesPaths, _config.Language, AchievementSchemaCache.Default, _launchHistory),
            _gameNames.Snapshot());

    private List<KnownInstall> KnownInstalls()
        => _gameCache.GetAll()
            .Select(game => new KnownInstall(game.AppId, RunningGame.InstallRoot(game.GameName, game.MetadataPath)))
            .ToList();

    private RunningGameChoice DetectPanelGame()
    {
        var installs = KnownInstalls();
        var foreground = AppUtilities.GetForegroundProcessPath();
        var match = RunningGame.MatchInstall(foreground, installs);
        if (match != null)
            return new RunningGameChoice(match, RunningGameHow.Foreground);

        var running = RunningGame.ChooseRunning(
            foreground,
            AppUtilities.GetRunningProcessPaths(),
            installs,
            AchievementLibrary.ReadStamps(_config.GseSavesPaths));
        if (running.AppId != null)
        {
            Logger.Info(
                $"Panel fallback: appid={running.AppId}, how={running.How}, " +
                $"foreground='{foreground ?? "none"}'");
        }
        return running;
    }

    private RunningGameChoice DetectRunningGame()
    {
        var installs = _gameCache.GetAll()
            .Select(game => new KnownInstall(game.AppId, RunningGame.InstallRoot(game.GameName, game.MetadataPath)))
            .ToList();
        var foreground = AppUtilities.GetForegroundProcessPath();

        // The hotkey is pressed with the game in front far more often than from the tray. Skip the
        // process walk — and the directory listing behind it — when that one path already answers.
        if (RunningGame.MatchInstall(foreground, installs) != null)
            return RunningGame.Choose(foreground, null, installs, null, Array.Empty<UnlockStamp>());

        return RunningGame.Choose(
            foreground,
            AppUtilities.GetRunningProcessPaths(),
            installs,
            _lastActiveAppId,
            AchievementLibrary.ReadStamps(_config.GseSavesPaths));
    }

    private void ToggleAllGames()
    {
        if (_allGamesWindow != null)
        {
            try { _allGamesWindow.Close(); }
            catch (InvalidOperationException) { _allGamesWindow = null; }
            return;
        }

        try
        {
            var games = SteamStoreNames.Apply(
                AchievementLibrary.Load(_gameCache.GetAll(), _config.GseSavesPaths, _config.Language, AchievementSchemaCache.Default, _launchHistory),
                _gameNames.Snapshot());
            Logger.Info($"All games: {games.Count} game(s)");
            var window = new AllGamesWindow(games, _config.AllGamesShortcut, _config.StrategeGameUrl, _config.SetStrategeGameUrl, _config.ScreenshotDirectory, _config.LinkTemplates, _config.UsefulGameUrls, _config.SetUsefulGameUrl);
            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_allGamesWindow, window))
                    _allGamesWindow = null;
            };
            _allGamesWindow = window;
            WpfWindowHost.ShowModeless(window);
            _ = RefreshAllGameNamesAsync(window, games);
        }
        catch (Exception ex)
        {
            Logger.Error($"Could not open the all-games window: {ex.Message}");
            _allGamesWindow = null;
        }
    }

    private async Task PrefetchGameNamesAsync()
    {
        try
        {
            await _gameNames.FetchMissingAsync(_gameCache.GetAll().Select(game => game.AppId)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not look up Steam names: {ex.Message}");
        }
    }

    private async Task RefreshPanelNamesAsync(OverlayPanelWindow window, IReadOnlyList<GameAchievementList> games)
    {
        try
        {
            var learned = await _gameNames.FetchMissingAsync(games.Select(game => game.AppId)).ConfigureAwait(false);
            if (learned.Count == 0)
                return;
            window.ApplyNames(_gameNames.Snapshot());
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not look up Steam names: {ex.Message}");
        }
    }

    private async Task RefreshGameNameAsync(GameAchievementsWindow window, string appId)
    {
        try
        {
            var learned = await _gameNames.FetchMissingAsync(new[] { appId }).ConfigureAwait(false);
            if (learned.TryGetValue(appId, out var name))
                window.ApplyName(name);
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not look up the Steam name for appid={appId}: {ex.Message}");
        }
    }

    private async Task RefreshAllGameNamesAsync(AllGamesWindow window, IReadOnlyList<GameAchievementList> games)
    {
        try
        {
            var learned = await _gameNames.FetchMissingAsync(games.Select(game => game.AppId)).ConfigureAwait(false);
            if (learned.Count == 0)
                return;

            window.ReplaceGames(SteamStoreNames.Apply(games, _gameNames.Snapshot()));
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not look up Steam names: {ex.Message}");
        }
    }

    private void ApplyStartWithWindows(bool enabled)
    {
        try
        {
            AppConfig.SetStartWithWindows(enabled);
            _startWithWindowsEnabled = enabled;
            Logger.Info($"Start with Windows: {enabled}");
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to set Start with Windows: {ex.Message}");
            MessageBox.Show($"{UiText.T("Could not change the Windows startup entry:")}\r\n\r\n{ex.Message}",
                "Achievement Overlay", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ExitApplication()
    {
        Logger.Info("Shutting down...");
        Dispose();
        Application.Exit();
    }

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
            return;
        _disposed = true;

        if (disposing)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            CloseLists();
            _panel?.Dispose();
            _panel = null;
            _sync?.Dispose();
            StrategeTipService.Current?.Dispose();
            StrategeTipService.Current = null;
            _gameNames.Dispose();
            SuspendHotkeys();
            _recentDisplay.Dispose();
            _watcher.Dispose();
            _notificationQueue.Dispose();
            _soundPlayer.Dispose();
            _activeIcon?.Dispose();
            _pausedIcon?.Dispose();
            Logger.Close();
        }
        base.Dispose(disposing);
    }

    private static void ShowConfigError(string heading, string detail)
    {
        var logContent = Logger.ReadAll();
        Logger.Close();
        var page = new TaskDialogPage
        {
            Heading = heading,
            Text = detail,
            Icon = TaskDialogIcon.Error,
            Caption = "Achievement Overlay",
            Buttons = { TaskDialogButton.OK }
        };
        if (!string.IsNullOrEmpty(logContent))
            page.Expander = new TaskDialogExpander { Text = logContent, CollapsedButtonText = UiText.T("Details"), ExpandedButtonText = UiText.T("Details"), Position = TaskDialogExpanderPosition.AfterFootnote };
        TaskDialog.ShowDialog(page);
        Environment.Exit(1);
    }

    private static bool GetStartWithWindows()
    {
        try
        {
            return AppConfig.IsStartWithWindows();
        }
        catch
        {
            return false;
        }
    }
}
