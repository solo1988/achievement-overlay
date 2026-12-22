using System.IO;
using System.Windows.Threading;

namespace AchievementOverlay;

/// <summary>
/// Opens the panel from the keyboard or from the controller combo, and is the only consumer of
/// gamepad state. Navigation never leaves this panel.
/// </summary>
public sealed class OverlayController : IDisposable
{
    private readonly AppConfig _config;
    private readonly Func<IReadOnlyList<GameAchievementList>> _loadGames;
    private readonly Func<RunningGameChoice> _runningGame;
    private readonly Func<string?>? _foregroundExe;
    private readonly OverlayLauncher? _launcher;
    private readonly SteamStoreDetailsCache? _store;
    private readonly Func<OverlayPanelWindow, IReadOnlyList<GameAchievementList>, Task>? _refreshNames;
    private readonly ComboDetector _combo = new();
    private readonly MenuTapTracker _menuTap = new();
    private readonly StickRepeater _stick = new();
    private readonly StickRepeater _rightStick = new();
    private readonly GameFreezeLedger _freeze = new();
    private readonly string _freezeFile;
    private XInputPoller? _poller;
    private OverlayPanelWindow? _window;
    private GamepadButtons _buttons;
    private long _triggerNextMs;
    private bool _disposed;
    private readonly System.Threading.Timer _watchdog;

    public OverlayController(
        AppConfig config,
        Func<IReadOnlyList<GameAchievementList>> loadGames,
        Func<RunningGameChoice> runningGame,
        Func<OverlayPanelWindow, IReadOnlyList<GameAchievementList>, Task>? refreshNames = null,
        Func<string?>? foregroundExe = null,
        OverlayLauncher? launcher = null,
        SteamStoreDetailsCache? store = null)
    {
        _config = config;
        _loadGames = loadGames;
        _runningGame = runningGame;
        _refreshNames = refreshNames;
        _foregroundExe = foregroundExe;
        _launcher = launcher;
        _store = store;
        _freezeFile = Path.Combine(AppContext.BaseDirectory, "panel-suspend.pid");
        Recover();
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Logger.Error(e.ExceptionObject?.ToString() ?? "Unhandled exception");
            Resume("unhandled");
        };
        System.Windows.Application.Current.DispatcherUnhandledException += (_, e) =>
        {
            Logger.Error(e.Exception.ToString());
            e.Handled = true;
            Resume("dispatcher");
        };
        System.Windows.Forms.Application.ThreadException += (_, e) =>
        {
            Logger.Error(e.Exception.ToString());
            Resume("thread");
        };
        _watchdog = new System.Threading.Timer(_ =>
        {
            if (_window == null && _freeze.SuspendedPid != null)
                Run(self => self.Resume("watchdog"));
        }, null, 2000, 2000);
        if (_config.GamepadPanelEnabled)
            StartPolling();
    }

    public bool IsOpen => _window != null;

    public void StartPolling()
    {
        if (_poller != null)
            return;
        _poller = new XInputPoller(OnGamepad);
        _poller.Start();
    }

    public void Toggle()
    {
        if (_window != null)
            Close("hotkey");
        else
            Open();
    }

    /// <summary>Opens the panel when it is not already visible.</summary>
    public void OpenIfClosed()
    {
        if (_window == null)
            Open();
    }

    public void Recover()
    {
        var pid = GameFreezeLedger.ReadCrashed(_freezeFile);
        if (pid == null)
            return;
        if (ProcessControl.TryResume(pid.Value))
            Logger.Info($"Resumed pid {pid.Value} left suspended by a previous run");
        else
            Logger.Warn($"Could not resume pid {pid.Value} left by a previous run");
        GameFreezeLedger.ClearCrashed(_freezeFile);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _watchdog.Dispose();
        _poller?.Dispose();
        Close("exit");
        Resume("dispose");
    }

    private void OnGamepad(GamepadState state)
    {
        var now = Environment.TickCount64;
        if (!state.Connected)
        {
            _buttons = GamepadButtons.None;
            _menuTap.Reset();
            return;
        }

        var menuLaunch = false;
        if (_config.GamepadPanelEnabled)
        {
            ComboDetector.TryParse(_config.GamepadCombo, out var combo);
            var hold = _config.GamepadHoldMs <= 0 ? 500 : _config.GamepadHoldMs;
            if (_combo.Tick(state.Buttons, now, combo, hold))
            {
                _menuTap.NoteComboFired(state.Buttons);
                Run(static self =>
                {
                    if (self._window != null)
                        self.Close("combo");
                    else
                        self.Open();
                });
            }
        }

        menuLaunch = _menuTap.Tick(state.Buttons);
        if (_window == null)
        {
            _buttons = state.Buttons;
            return;
        }

        var commands = new List<PanelCommand>();
        commands.AddRange(ComboDetector.Edges(_buttons, state.Buttons));
        if (menuLaunch)
            commands.Add(PanelCommand.LaunchGame);
        var stick = _stick.Tick(state.StickX, state.StickY, now);
        if (stick != null)
            commands.Add(stick.Value);
        var rightStick = _rightStick.Tick(state.RightStickX, state.RightStickY, now);
        if (rightStick != null)
            commands.Add(rightStick.Value);
        var left = state.LeftTrigger > 80;
        var right = state.RightTrigger > 80;
        if ((left || right) && now >= _triggerNextMs)
        {
            commands.Add(right ? PanelCommand.NextSection : PanelCommand.PreviousSection);
            _triggerNextMs = now + 180;
        }
        else if (!left && !right)
        {
            _triggerNextMs = 0;
        }

        _buttons = state.Buttons;
        if (commands.Count == 0)
            return;

        Run(self =>
        {
            var window = self._window;
            if (window == null)
                return;
            window.NoteGamepad();
            foreach (var command in commands)
                window.Apply(command);
        });
    }

    public void Open()
    {
        if (_window != null)
            return;

        IReadOnlyList<GameAchievementList> games;
        try
        {
            games = _loadGames();
        }
        catch (Exception ex)
        {
            Logger.Error($"Panel could not load games: {ex.Message}");
            return;
        }

        var running = _runningGame();
        var foregroundId = running.AppId;
        var foreground = foregroundId == null ? null : games.FirstOrDefault(game => game.AppId == foregroundId);
        var inGame = foreground != null;
        var foregroundMatched = inGame && running.How == RunningGameHow.Foreground;
        if (inGame && foregroundId != null)
        {
            _launcher?.History.RecordLaunch(foregroundId, DateTime.UtcNow);
            if (foregroundMatched)
            {
                var exe = _foregroundExe?.Invoke();
                if (!string.IsNullOrWhiteSpace(exe))
                    _launcher?.RememberRunning(foregroundId, exe);
            }
        }
        Logger.Info(foregroundId == null
            ? "Panel game: no running game"
            : $"Panel game: appid={foregroundId}, how={running.How}");
        string? backdrop = null;
        if (foregroundMatched && _config.PauseGameOnPanel)
            backdrop = CaptureBackdrop();

        var filter = PanelNavigator.OpeningFilter(_config.PanelDefaultFilter, _config.PanelLastFilter);
        var window = new OverlayPanelWindow(
            games,
            foreground,
            _config.ScreenshotDirectory,
            _config.LoadStrategeTips,
            _config.PanelBackdropOpacity,
            _config.PanelUiScale,
            filter,
            Path.Combine(AppContext.BaseDirectory, "useful"),
            _config.GseSavesPaths,
            _config.LinkTemplates,
            _config.UsefulGameUrls,
            _config.FirecrawlApiKey,
            _config.UseWebViewFallback,
            _config.UseJinaReaderFallback,
            _config.UseGameBackground,
            launcher: _launcher,
            store: _store,
            config: _config);
        if (backdrop != null)
            window.SetBackdrop(backdrop);
        window.Dismissed += () =>
        {
            if (_config.PanelDefaultFilter == "Remember")
                _config.UpdateConfigValue(nameof(SettingsData.PanelLastFilter), window.CurrentFilter.ToString());
            Close("back");
        };
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_window, window))
                _window = null;
            Resume("closed");
        };

        var area = AppUtilities.GetForegroundWindowRect();
        window.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
        window.Left = area.Left;
        window.Top = area.Top;
        window.Width = Math.Max(640, area.Width);
        window.Height = Math.Max(480, area.Height);

        if (foregroundMatched && _config.PauseGameOnPanel)
            FreezeForeground();

        _window = window;
        try
        {
            WpfWindowHost.ShowModeless(window);
            window.Activate();
            if (_refreshNames != null)
                _ = _refreshNames(window, games);
        }
        catch (Exception ex)
        {
            Logger.Error($"Panel failed to open: {ex.Message}");
            _window = null;
            Resume("open-failed");
        }
    }

    private void Close(string why)
    {
        var window = _window;
        _window = null;
        if (window != null)
        {
            try { window.Close(); }
            catch (InvalidOperationException) { }
        }

        Resume(why);
    }

    private void FreezeForeground()
    {
        if (!ProcessControl.TryForeground(out var pid, out var path))
            return;
        var ours = Path.GetFileName(Environment.ProcessPath) ?? "AchievementOverlay.exe";
        if (!GameFreeze.ShouldFreeze(path, ours, GameFreeze.ParseExclusions(_config.PauseExclusions)))
        {
            Logger.Info($"Panel left '{path}' running");
            return;
        }

        if (!_freeze.TryMarkSuspended(pid, _freezeFile))
            return;
        if (!ProcessControl.TrySuspend(pid))
        {
            _freeze.MarkResumed(_freezeFile);
            Logger.Warn($"Could not suspend pid {pid} ({path})");
            return;
        }

        Logger.Info($"Suspended pid {pid} ({path})");
    }

    private void Resume(string why)
    {
        var pid = _freeze.MarkResumed(_freezeFile);
        if (pid == null)
            return;
        if (ProcessControl.TryResume(pid.Value))
            Logger.Info($"Resumed pid {pid.Value} ({why})");
        else
            Logger.Warn($"Could not resume pid {pid.Value} ({why})");
    }

    private static string? CaptureBackdrop()
    {
        try
        {
            var bounds = AppUtilities.TryForegroundMonitorBounds() ?? AppUtilities.PrimaryMonitorBounds();
            var path = Path.Combine(Path.GetTempPath(), "achievement-overlay-panel.png");
            return UnlockScreenshot.Save(path, bounds);
        }
        catch (Exception ex)
        {
            Logger.Warn($"Panel backdrop failed: {ex.Message}");
            return null;
        }
    }

    private void Run(Action<OverlayController> action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.CheckAccess())
            action(this);
        else
            dispatcher.BeginInvoke(new Action(() => action(this)), DispatcherPriority.Input);
    }
}
