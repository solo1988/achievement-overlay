using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AchievementOverlay;

public sealed class OverlayCard
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Kind { get; init; } = "";
    public string? Payload { get; init; }
    public AchievementRow? Achievement { get; init; }
    public GameAchievementList? Game { get; init; }
    public string? ScreenshotPath { get; init; }
}

public readonly record struct DetailFocus(bool Browser, string Value);

/// <summary>
/// The PS5-style panel. Selection is the navigator's index, not WPF keyboard focus, so a controller
/// and the keyboard move the same highlight.
/// </summary>
public partial class OverlayPanelWindow : Window
{
    private readonly List<GameAchievementList> _games;
    private readonly string _screenshotRoot;
    private readonly bool _tipsEnabled;
    private PanelNav _nav;
    private bool _fromLibrary;
    private bool _keyboard = true;
    private GameAchievementList? _game;
    private const double DetailLine = 64;

    private List<OverlayCard> _cards = new();
    private readonly List<DetailFocus> _focus = new();
    private readonly List<Border> _linkHosts = new();
    private FrameworkElement? _selected;
    private int _libraryIndex;
    private bool _viewerOpen;

    private readonly string _usefulRoot;
    private readonly IReadOnlyList<string> _savesRoots;
    private readonly int _backdropPercent;
    private readonly int _uiScalePercent;
    private readonly PanelFilter _openingFilter;
    private readonly IReadOnlyList<string> _linkTemplates;
    private readonly IReadOnlyDictionary<string, string> _linkOverrides;
    private readonly string? _firecrawlKey;
    private readonly bool _useWebViewFallback;
    private readonly bool _useJinaReaderFallback;
    private readonly bool _useGameBackground;
    private readonly GameBackgroundCache _backgrounds;
    private readonly OverlayLauncher? _launcher;
    private readonly SteamStoreDetailsCache _store;
    private readonly AppConfig? _config;
    private readonly Func<PowerAction, bool> _powerExecutor;
    private string? _artAppId;
    private int _artGeneration;
    private string? _hoverAppId;
    private SteamStoreDetails? _overview;
    private int _mediaIndex;
    private string? _overviewAppId;
    private string? _overviewLoadingAppId;
    private string? _overviewFailedAppId;
    private SteamVideoPlayerWindow? _trailer;
    private readonly List<SteamScreenshot> _viewerShots = new();
    private int _viewerIndex;
    private string? _viewerAppId;
    private int _viewerLoad;
    private bool _powerDialogOpen;

    public OverlayPanelWindow(
        IReadOnlyList<GameAchievementList> games,
        GameAchievementList? foreground,
        string screenshotRoot,
        bool tipsEnabled,
        int backdropPercent = 76,
        int uiScalePercent = 100,
        PanelFilter filter = PanelFilter.NotObtained,
        string? usefulRoot = null,
        IEnumerable<string>? savesRoots = null,
        IEnumerable<string>? linkTemplates = null,
        IReadOnlyDictionary<string, string>? linkOverrides = null,
        string? firecrawlKey = null,
        bool useWebViewFallback = true,
        bool useJinaReaderFallback = true,
        bool useGameBackground = false,
        GameBackgroundCache? backgrounds = null,
        OverlayLauncher? launcher = null,
        SteamStoreDetailsCache? store = null,
        AppConfig? config = null,
        Func<PowerAction, bool>? powerExecutor = null)
    {
        _launcher = launcher;
        _store = store ?? new SteamStoreDetailsCache(
            Path.Combine(AppContext.BaseDirectory, "cache"),
            new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
        _config = config;
        _powerExecutor = powerExecutor ?? PowerControl.Execute;
        _games = AchievementCatalog.SortGames(games);
        _screenshotRoot = screenshotRoot;
        _tipsEnabled = tipsEnabled;
        _backdropPercent = Math.Clamp(backdropPercent, 40, 95);
        _uiScalePercent = Math.Clamp(uiScalePercent, 85, 130);
        _openingFilter = filter;
        _usefulRoot = string.IsNullOrWhiteSpace(usefulRoot) ? Path.Combine(AppContext.BaseDirectory, "useful") : usefulRoot;
        _savesRoots = savesRoots?.ToList() ?? new List<string>();
        _linkTemplates = linkTemplates?.ToList() ?? LinkTemplates.DefaultLines().ToList();
        _linkOverrides = linkOverrides ?? new Dictionary<string, string>();
        _firecrawlKey = firecrawlKey;
        _useWebViewFallback = useWebViewFallback;
        _useJinaReaderFallback = useJinaReaderFallback;
        _useGameBackground = useGameBackground;
        _backgrounds = backgrounds ?? new GameBackgroundCache(
            Path.Combine(AppContext.BaseDirectory, "cache"),
            new HttpClient { Timeout = GameBackgroundCache.RequestTimeout });
        InitializeComponent();
        ArtLayer.Opacity = _backdropPercent / 100.0;
        Panel.LayoutTransform = new ScaleTransform(_uiScalePercent / 100.0, _uiScalePercent / 100.0);
        RoundClip(Panel, 20);
        var alpha = (byte)Math.Round(_backdropPercent / 100.0 * 255);
        Scrim.Background = new SolidColorBrush(Color.FromArgb(alpha, 0x08, 0x0A, 0x10));
        if (foreground == null)
        {
            _nav = new PanelNav(true, PanelTab.Achievements, 0, 0, Shelf: DefaultShelf());
            _fromLibrary = true;
        }
        else
        {
            _game = foreground;
            _nav = new PanelNav(false, PanelTab.Achievements, 0, 0, filter);
        }

        Loaded += (_, _) => PlayEntrance();
        Closed += (_, _) => CloseTrailer();
        PreviewKeyDown += OnKey;
        Render();
    }

    public bool Library => _nav.Library;

    public PanelFilter CurrentFilter => _nav.Filter;

    /// <summary>The game under the library cursor, or the game whose achievements are open.</summary>
    public string? SelectedAppId
    {
        get
        {
            if (!_nav.Library)
                return _game?.AppId;
            if (_nav.Index < 0 || _nav.Index >= _cards.Count)
                return null;
            return _cards[_nav.Index].Game?.AppId;
        }
    }

    /// <summary>
    /// Replaces fallback titles with Steam names. The library cursor stays on the same AppID even
    /// when the new names change the sort order.
    /// </summary>
    public void ApplyNames(IReadOnlyDictionary<string, string> names)
    {
        if (names == null || names.Count == 0)
            return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ApplyNames(names));
            return;
        }

        var selected = SelectedAppId;
        for (var i = 0; i < _games.Count; i++)
        {
            if (names.TryGetValue(_games[i].AppId, out var name) && !string.IsNullOrWhiteSpace(name))
                _games[i] = _games[i].WithName(name);
        }

        var sorted = AchievementCatalog.SortGames(_games);
        _games.Clear();
        _games.AddRange(sorted);
        if (_nav.Library)
            _nav = _nav with { Shelf = _nav.Shelf };

        if (_game != null && names.TryGetValue(_game.AppId, out var current) && !string.IsNullOrWhiteSpace(current))
            _game = _game.WithName(current);

        if (_nav.Library && selected != null)
        {
            var index = _games.FindIndex(game => game.AppId == selected);
            if (index >= 0)
                _nav = _nav with { Index = index };
        }

        Render();
    }

    public event Action? Dismissed;

    private void RefreshGameArt()
    {
        if (!_useGameBackground)
            return;

        var appId = _hoverAppId ?? SelectedAppId;
        if (string.IsNullOrEmpty(appId))
        {
            ShowGameArt(null);
            return;
        }

        if (string.Equals(_artAppId, appId, StringComparison.Ordinal) && ArtLayer.Visibility == Visibility.Visible)
            return;

        var cached = _backgrounds.Existing(appId);
        if (cached != null)
        {
            ShowGameArt(cached, appId);
            return;
        }

        ShowGameArt(null);
        var generation = ++_artGeneration;
        _ = LoadGameArtAsync(appId, generation);
    }

    private async Task LoadGameArtAsync(string appId, int generation)
    {
        try
        {
            await Task.Delay(120).ConfigureAwait(false);
            var path = await _backgrounds.EnsureAsync(appId, enabled: true).ConfigureAwait(false);
            if (path == null)
                return;
            await Dispatcher.InvokeAsync(() =>
            {
                if (generation == _artGeneration && string.Equals(_hoverAppId ?? SelectedAppId, appId, StringComparison.Ordinal))
                    ShowGameArt(path, appId);
            });
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException)
        {
            Logger.Warn($"Game artwork {appId}: {ex.Message}");
        }
    }

    private void ShowGameArt(string? path, string? appId = null)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
        {
            GameArt.Source = null;
            ArtLayer.Visibility = Visibility.Collapsed;
            _artAppId = null;
            return;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            GameArt.Source = image;
            ArtLayer.Visibility = Visibility.Visible;
            _artAppId = appId;
        }
        catch (Exception ex)
        {
            Logger.Error($"Game artwork: {ex}");
            GameArt.Source = null;
            ArtLayer.Visibility = Visibility.Collapsed;
            _artAppId = null;
        }
    }

    public void SetBackdrop(string? pngPath)
    {
        if (string.IsNullOrEmpty(pngPath) || !File.Exists(pngPath))
            return;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(pngPath);
            image.EndInit();
            image.Freeze();
            Backdrop.Source = image;
        }
        catch (Exception ex)
        {
            Logger.Error($"Panel backdrop: {ex}");
        }
    }

    public void Apply(PanelCommand command)
    {
        if (_powerDialogOpen)
        {
            if (PowerMenu.IsCancel(command))
                HidePowerDialog();
            else if (PowerMenu.ActionFor(command) is { } action)
                RunPowerAction(action);
            return;
        }

        if (_nav.Library && command == PanelCommand.PlayGame)
        {
            ShowPowerDialog();
            return;
        }

        if (_trailer != null)
        {
            if (command is PanelCommand.Back or PanelCommand.PlayGame)
                CloseTrailer();
            return;
        }

        if (_viewerOpen)
        {
            if (command is PanelCommand.Back)
                HideViewer();
            else if (command is PanelCommand.Left or PanelCommand.PreviousTab)
                StepScreenshot(-1);
            else if (command is PanelCommand.Right or PanelCommand.NextTab)
                StepScreenshot(1);
            return;
        }

        if (!_nav.Library && _nav.Section == PanelSection.Overview)
        {
            if (command == PanelCommand.Left)
            {
                StepMedia(-1);
                return;
            }

            if (command == PanelCommand.Right)
            {
                StepMedia(1);
                return;
            }

            if (command == PanelCommand.Confirm)
            {
                OpenSelectedMedia();
                return;
            }

            if (command == PanelCommand.PlayGame)
            {
                LaunchCurrentGame();
                return;
            }
        }
        var previous = _nav;
        var count = _cards.Count;
        var columns = _nav.Library ? LibraryColumnCount() : 1;
        var move = PanelNavigator.Apply(_nav, command, count, columns, _fromLibrary, DetailMaxScroll(), _focus.Count, PageSize());
        if (move.Close)
        {
            CloseTrailer();
            Dismissed?.Invoke();
            return;
        }

        _nav = move.Nav;
        if (previous.Section == PanelSection.Overview && _nav.Section != PanelSection.Overview)
            CloseTrailer();
        if (_nav.Library)
        {
            CloseTrailer();
            _game = null;
        }
        if (!previous.Library && _nav.Library)
            _nav = _nav with { Index = _libraryIndex };
        if (move.OpenLink)
        {
            OpenFocusedLink();
            return;
        }

        if (move.Confirm && command == PanelCommand.Confirm)
        {
            if (!_nav.Library && _nav.Pane == PanelPane.Details)
            {
                if (CollectActionVisible())
                    CollectTips();
            }
            else
                ActivateCard();
        }

        if (previous.Library == _nav.Library
            && previous.Tab == _nav.Tab
            && previous.Index == _nav.Index
            && previous.Filter == _nav.Filter
            && previous.Pane == PanelPane.Details
            && _nav.Pane == PanelPane.Details)
        {
            PaintLinkFocus();
            ApplyDetailScroll();
            if (previous.LinkIndex != _nav.LinkIndex && _nav.LinkIndex >= 0 && _nav.LinkIndex < _linkHosts.Count)
                _linkHosts[_nav.LinkIndex].BringIntoView();
            PaintPanes();
            Hints.Text = HintText();
            return;
        }

        Render();
    }

    private int DetailMaxScroll()
    {
        if (_nav.Pane != PanelPane.Details || DetailScroll.ViewportHeight <= 0 || DetailScroll.ExtentHeight <= 0)
            return 4000;
        return Math.Max(0, (int)Math.Ceiling((DetailScroll.ExtentHeight - DetailScroll.ViewportHeight) / DetailLine));
    }

    private int PageSize()
    {
        if (_nav.Library)
            return 2;
        if (_nav.Pane != PanelPane.Details)
            return 5;
        var lines = (int)Math.Floor(DetailScroll.ViewportHeight / DetailLine);
        return lines >= 2 ? lines : 8;
    }

    public void NoteKeyboard()
    {
        _keyboard = true;
        if (_nav.Library && !_powerDialogOpen)
            RenderLibraryActions();
        Hints.Text = HintText();
    }

    public void NoteGamepad()
    {
        _keyboard = false;
        if (_nav.Library && !_powerDialogOpen)
            RenderLibraryActions();
        Hints.Text = HintText();
    }

    /// <summary>True while the power dialog covers the library.</summary>
    public bool PowerDialogOpen => _powerDialogOpen;

    private void ShowPowerDialog()
    {
        _powerDialogOpen = true;
        RenderPowerDialog();
        LibraryActions.Children.Clear();
        PowerStatus.Visibility = Visibility.Collapsed;
        PowerDialog.Visibility = Visibility.Visible;
        Hints.Text = HintText();
    }

    private void HidePowerDialog()
    {
        _powerDialogOpen = false;
        PowerDialog.Visibility = Visibility.Collapsed;
        RenderLibraryActions();
        Hints.Text = HintText();
    }

    private void RunPowerAction(PowerAction action)
    {
        var ok = false;
        try
        {
            ok = _powerExecutor(action);
        }
        catch (Exception ex)
        {
            Logger.Error($"Power action {action}: {ex}");
        }

        if (ok)
        {
            HidePowerDialog();
            return;
        }

        PowerStatus.Text = action == PowerAction.Shutdown
            ? UiText.T("Could not shut down the computer.")
            : UiText.T("Could not put the computer to sleep.");
        PowerStatus.Visibility = Visibility.Visible;
    }

    private void PowerBackdropClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, PowerDialog))
            HidePowerDialog();
    }

    private void PowerOptionClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is System.Windows.Controls.Button button && button.Tag is PanelCommand command
            && PowerMenu.ActionFor(command) is { } action)
            RunPowerAction(action);
    }

    private void PowerCancelClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        HidePowerDialog();
    }

    private void RenderPowerDialog()
    {
        PowerTitle.Text = UiText.T("Power");
        PowerSubtitle.Text = UiText.T("Choose an action");
        PowerOptions.Children.Clear();
        PowerOptions.Children.Add(PowerOption(UiText.T("Shut down computer"), "X", PanelCommand.PlayGame, PowerOptionClick));
        PowerOptions.Children.Add(PowerOption(UiText.T("Sleep"), "Y", PanelCommand.NextLink, PowerOptionClick));
        var cancel = PowerOption(UiText.T("Cancel"), "B", PanelCommand.Back, null);
        cancel.Click += PowerCancelClick;
        PowerOptions.Children.Add(cancel);
    }

    /// <summary>
    /// The library's bottom-left action, drawn like the Play button on a game page. It opens the
    /// power dialog; the same dialog opens with X on the controller from the library.
    /// </summary>
    private void RenderLibraryActions()
    {
        LibraryActions.Children.Clear();
        if (!_nav.Library || _powerDialogOpen)
            return;
        var label = _keyboard ? UiText.T("Shut down computer") : "[X] " + UiText.T("Shut down computer");
        var power = OverviewAction(label, true, primary: true);
        power.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        power.Margin = new Thickness(0);
        power.ToolTip = UiText.T("Open the power menu");
        power.Click += (_, _) => ShowPowerDialog();
        LibraryActions.Children.Add(power);
    }

    private static System.Windows.Controls.Button PowerOption(
        string label, string key, PanelCommand command, RoutedEventHandler? click)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new TextBlock
        {
            Text = label,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(text, 0);
        row.Children.Add(text);
        var cap = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 3, 12, 4),
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = key, FontSize = 15, FontWeight = FontWeights.SemiBold }
        };
        Grid.SetColumn(cap, 1);
        row.Children.Add(cap);
        var button = new System.Windows.Controls.Button
        {
            Content = row,
            Tag = command,
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(22, 12, 22, 12),
            FontSize = 17,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
            Cursor = System.Windows.Input.Cursors.Hand,
            Foreground = Brushes.White,
            Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1)
        };
        button.Template = PowerPillTemplate();
        button.MouseEnter += (_, _) => button.Background = new SolidColorBrush(Color.FromArgb(0x3B, 0xFF, 0xFF, 0xFF));
        button.MouseLeave += (_, _) => button.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        if (click != null)
            button.Click += click;
        return button;
    }

    private static ControlTemplate PowerPillTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(22));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Stretch);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        return new ControlTemplate(typeof(System.Windows.Controls.Button)) { VisualTree = border };
    }

    private void OnKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        NoteKeyboard();
        // A held X (or Y) must not walk through the power dialog: the auto-repeat of the same key
        // press that opened it would otherwise choose the action. Gamepad edges already work this way.
        if (e.IsRepeat && (_powerDialogOpen || (_nav.Library && e.Key == System.Windows.Input.Key.X))
            && (e.Key is System.Windows.Input.Key.X or System.Windows.Input.Key.Y))
        {
            e.Handled = true;
            return;
        }
        var command = e.Key switch
        {
            System.Windows.Input.Key.Left => PanelCommand.Left,
            System.Windows.Input.Key.Right => PanelCommand.Right,
            System.Windows.Input.Key.Up => PanelCommand.Up,
            System.Windows.Input.Key.Down => PanelCommand.Down,
            System.Windows.Input.Key.Enter => PanelCommand.Confirm,
            System.Windows.Input.Key.X => PanelCommand.PlayGame,
            System.Windows.Input.Key.Escape => PanelCommand.Back,
            System.Windows.Input.Key.Q => PanelCommand.PreviousTab,
            System.Windows.Input.Key.E => PanelCommand.NextTab,
            System.Windows.Input.Key.D1 => PanelCommand.PreviousSection,
            System.Windows.Input.Key.D2 => PanelCommand.NextSection,
            System.Windows.Input.Key.OemOpenBrackets => PanelCommand.PreviousSection,
            System.Windows.Input.Key.OemCloseBrackets => PanelCommand.NextSection,
            System.Windows.Input.Key.Y => PanelCommand.NextLink,
            System.Windows.Input.Key.Tab when e.KeyboardDevice.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift) => PanelCommand.PreviousLink,
            System.Windows.Input.Key.Tab => PanelCommand.NextLink,
            System.Windows.Input.Key.PageDown => PanelCommand.ScrollDown,
            System.Windows.Input.Key.PageUp => PanelCommand.ScrollUp,
            _ => (PanelCommand?)null
        };
        if (command == null)
            return;
        e.Handled = true;
        Apply(command.Value);
    }

    private void ActivateCard()
    {
        try
        {
            ActivateCardCore();
        }
        catch (Exception ex)
        {
            Logger.Error($"Activate card: {ex}");
        }
    }

    private void ActivateCardCore()
    {
        if (_nav.Index < 0 || _nav.Index >= _cards.Count)
            return;
        var card = _cards[_nav.Index];
        switch (card.Kind)
        {
            case "game" when card.Game != null:
                OpenLibraryGame(card.Game);
                break;
            case "youtube" when card.Payload != null:
                AchievementLinks.Open(card.Payload);
                break;
            case "guides" when card.Payload != null:
                AchievementLinks.Open(card.Payload);
                break;
            case "folder" when card.Payload != null:
                OpenFolder(card.Payload);
                break;
            case "shot" when card.Payload != null:
                OpenFolder(Path.GetDirectoryName(card.Payload) ?? card.Payload);
                break;
            case "collect" when _game != null:
                CollectTips();
                break;
        }
    }

    private void CollectTips()
    {
        if (_game == null || !_tipsEnabled || StrategeTipService.Current == null)
            return;
        StrategeTipService.Current.BeginCollect(_game.AppId, _game.GameName, TipSession.Names(_game));
    }

    private bool CollectActionVisible()
    {
        var game = CurrentGame();
        if (game == null || !_tipsEnabled || GameHasTips(game))
            return false;
        if (_cards.Count == 0)
            return true;
        var achievement = _cards[Math.Clamp(_nav.Index, 0, _cards.Count - 1)].Achievement;
        if (achievement == null)
            return true;
        var cached = StrategeTipService.Current?.Cache.Load(game.AppId);
        return cached == null
            || !cached.Achievements.TryGetValue(achievement.ApiName, out var tips)
            || tips.Tips.Count == 0;
    }

    private void OpenFocusedLink()
    {
        if (_nav.LinkIndex < 0 || _nav.LinkIndex >= _focus.Count)
            return;
        var item = _focus[_nav.LinkIndex];
        if (item.Browser)
        {
            AchievementLinks.Open(item.Value);
            Dismissed?.Invoke();
            return;
        }

        ShowViewer(item.Value);
    }

    private void ShowViewer(string value)
    {
        _viewerOpen = true;
        Viewer.Visibility = Visibility.Visible;
        ViewerImage.Source = null;
        if (File.Exists(value))
        {
            ShowFrozen(ViewerImage, value, 1600);
            return;
        }

        _ = LoadViewerFromUrl(value);
    }

    private async Task LoadViewerFromUrl(string url)
    {
        var path = await StrategeImageCache.EnsureAsync(url).ConfigureAwait(true);
        if (!_viewerOpen || string.IsNullOrEmpty(path))
            return;
        ShowFrozen(ViewerImage, path, 1600);
    }

    private void HideViewer()
    {
        _viewerOpen = false;
        _viewerShots.Clear();
        _viewerAppId = null;
        Viewer.Visibility = Visibility.Collapsed;
        ViewerImage.Source = null;
    }

    private void CloseViewer(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is System.Windows.Controls.Button)
            return;
        e.Handled = true;
        HideViewer();
    }

    private void ViewerPrevClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        StepScreenshot(-1);
    }

    private void ViewerNextClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        StepScreenshot(1);
    }

    private void ViewerCloseClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        HideViewer();
    }

    internal void OpenScreenshotViewer(GameAchievementList game, IReadOnlyList<SteamScreenshot> shots, int index)
    {
        if (shots.Count == 0)
            return;
        _viewerShots.Clear();
        _viewerShots.AddRange(shots);
        _viewerIndex = Math.Clamp(index, 0, shots.Count - 1);
        _viewerAppId = game.AppId;
        _viewerOpen = true;
        Viewer.Visibility = Visibility.Visible;
        ViewerClose.Content = UiText.T("Close");
        _ = ShowCurrentScreenshotAsync();
        _ = _store.PrefetchScreenshotsAsync(game.AppId, shots, _viewerIndex);
    }

    private void StepScreenshot(int delta)
    {
        if (_viewerShots.Count == 0)
            return;
        _viewerIndex = (_viewerIndex + delta + _viewerShots.Count) % _viewerShots.Count;
        _ = ShowCurrentScreenshotAsync();
        if (_viewerAppId != null)
            _ = _store.PrefetchScreenshotsAsync(_viewerAppId, _viewerShots, _viewerIndex);
    }

    private async Task ShowCurrentScreenshotAsync()
    {
        if (!_viewerOpen || _viewerShots.Count == 0 || _viewerAppId == null)
            return;
        var shot = _viewerShots[_viewerIndex];
        var shotNumber = _viewerIndex + 1;
        var thumbUrl = string.IsNullOrWhiteSpace(shot.Thumbnail) ? shot.Full : shot.Thumbnail;
        var fullUrl = string.IsNullOrWhiteSpace(shot.Full) ? shot.Thumbnail : shot.Full;
        var load = ++_viewerLoad;
        try
        {
            await ShowViewerMediaAsync(load, _viewerAppId, thumbUrl, SteamStoreDetailsCache.ShotThumbName(shotNumber), SteamStoreDetailsCache.PreviewDecodeWidth)
                .ConfigureAwait(true);
            await ShowViewerMediaAsync(load, _viewerAppId, fullUrl, SteamStoreDetailsCache.ShotFullName(shotNumber), SteamStoreDetailsCache.FullDecodeWidth)
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Logger.Error($"Screenshot viewer: {ex}");
        }
    }

    private async Task ShowViewerMediaAsync(int load, string appId, string url, string fileName, int decodeWidth)
    {
        if (!_viewerOpen || load != _viewerLoad)
            return;
        var cached = _store.ExistingMedia(appId, fileName);
        if (cached != null)
            await AssignViewerAsync(load, cached, decodeWidth).ConfigureAwait(true);

        var path = await _store.EnsureMediaAsync(appId, url, fileName).ConfigureAwait(true);
        if (!_viewerOpen || load != _viewerLoad || path == null)
            return;
        if (string.Equals(path, cached, StringComparison.OrdinalIgnoreCase))
            return;
        await AssignViewerAsync(load, path, decodeWidth).ConfigureAwait(true);
    }

    private async Task AssignViewerAsync(int load, string path, int decodeWidth)
    {
        var image = await Task.Run(() => DecodeMedia(path, decodeWidth)).ConfigureAwait(true);
        if (!_viewerOpen || load != _viewerLoad || image == null)
            return;
        ViewerImage.Source = image;
    }

    internal int ScreenshotViewerIndex => _viewerIndex;
    internal bool ScreenshotViewerOpen => _viewerOpen;

    private void CloseTrailer()
    {
        var trailer = _trailer;
        _trailer = null;
        if (trailer == null)
            return;
        try
        {
            trailer.Close();
        }
        catch (Exception ex)
        {
            Logger.Error($"Trailer close: {ex}");
        }
    }

    private void LaunchCurrentGame()
    {
        if (_game != null && _launcher?.Launch(_game.AppId, _game.GameName) == true)
            Dismissed?.Invoke();
    }

    private void OpenSelectedMedia()
    {
        var items = MediaItems(_overview);
        if (items.Count == 0 || _game == null)
            return;
        _mediaIndex = Math.Clamp(_mediaIndex, 0, items.Count - 1);
        var current = items[_mediaIndex];
        if (current.Movie != null)
        {
            PlayTrailer(current.Movie);
            return;
        }

        var shots = _overview?.Screenshots ?? [];
        var shotIndex = Math.Max(0, _mediaIndex - (_overview?.Movies.Count ?? 0));
        OpenScreenshotViewer(_game, shots, shotIndex);
    }

    private void ShowFrozen(Image image, string path, int width)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var source = TipLineView.LoadFrozen(path, width);
            if (source != null)
                image.Source = source;
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        // The default request also scrolls sideways when a focused card is wider than the
        // viewport, which walked the whole panel off the monitor. Only the vertical offset moves.
        e.Handled = true;
        if (sender is not ScrollViewer viewer || e.TargetObject is not FrameworkElement element)
            return;
        if (element == viewer || !viewer.IsAncestorOf(element))
            return;

        var top = element.TranslatePoint(new Point(0, 0), viewer).Y;
        var bottom = top + element.ActualHeight;
        if (top < 0)
            viewer.ScrollToVerticalOffset(viewer.VerticalOffset + top);
        else if (bottom > viewer.ViewportHeight)
            viewer.ScrollToVerticalOffset(viewer.VerticalOffset + (bottom - viewer.ViewportHeight));
        viewer.ScrollToHorizontalOffset(0);
    }

    private bool _lockingScroll;

    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer viewer || _lockingScroll || viewer.HorizontalOffset == 0)
        {
            if (sender is ScrollViewer still)
                SyncDetailLine(still);
            return;
        }

        _lockingScroll = true;
        viewer.ScrollToHorizontalOffset(0);
        _lockingScroll = false;
        SyncDetailLine(viewer);
    }

    private void SyncDetailLine(ScrollViewer viewer)
    {
        if (!ReferenceEquals(viewer, DetailScroll) || _nav.Library || _nav.Pane != PanelPane.Details)
            return;
        var line = Math.Max(0, (int)Math.Round(viewer.VerticalOffset / DetailLine));
        if (line != _nav.Scroll)
            _nav = _nav with { Scroll = line };
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not open '{path}': {ex.Message}");
        }
    }

    private void Render()
    {
        try
        {
            RenderCore();
        }
        catch (Exception ex)
        {
            Logger.Error($"Overlay render: {ex}");
        }
    }

    private void RenderCore()
    {
        _cards = BuildCards();
        if (_cards.Count == 0)
            _nav = _nav with { Index = 0 };
        else if (_nav.Index >= _cards.Count)
            _nav = _nav with { Index = _cards.Count - 1 };

        if (!_fromLibrary && !_nav.Library && _nav.Section == PanelSection.Overview)
            _nav = _nav with { Section = PanelSection.Achievements };

        var game = CurrentGame();
        if (_nav.Library)
        {
            TitleText.Text = UiText.T("Library");
            SubtitleText.Text = UiText.T("Games by last launch");
            PercentText.Text = "";
            ProgressText.Text = $"{LibraryCards().Count}";
            Progress.Value = 0;
            Panel.VerticalAlignment = VerticalAlignment.Stretch;
            DetailColumn.Width = new GridLength(0);
            DetailPane.Visibility = Visibility.Collapsed;
            ListPane.Margin = new Thickness(0);
            ListPane.BorderBrush = Brushes.Transparent;
            ListPane.Background = Brushes.Transparent;
        }
        else if (game != null)
        {
            var percent = game.TotalCount == 0 ? 0 : (int)Math.Round(100.0 * game.EarnedCount / game.TotalCount);
            TitleText.Text = game.GameName;
            SubtitleText.Text = HeaderMeta(game);
            PercentText.Text = $"{percent}%";
            ProgressText.Text = game.Summary;
            Progress.Value = game.TotalCount == 0 ? 0 : (double)game.EarnedCount / game.TotalCount;
            Panel.VerticalAlignment = VerticalAlignment.Stretch;
            DetailColumn.Width = new GridLength(2, GridUnitType.Star);
            DetailPane.Visibility = Visibility.Visible;
            ListPane.Margin = new Thickness(0, 0, 16, 0);
            PaintPanes();
        }

        TopTabs.Children.Clear();
        Tabs.Children.Clear();
        if (_nav.Library)
        {
            var current = ShelfGames(LibraryShelf.Current).Count;
            var archive = ShelfGames(LibraryShelf.Archive).Count;
            Tabs.Children.Add(ShelfPill($"{UiText.T("Current")} ({current})", LibraryShelf.Current));
            Tabs.Children.Add(ShelfPill($"{UiText.T("Archive")} ({archive})", LibraryShelf.Archive));
        }
        else if (game != null)
        {
            if (_fromLibrary)
                TopTabs.Children.Add(Pill(UiText.T("Overview"), _nav.Section == PanelSection.Overview));
            TopTabs.Children.Add(Pill(UiText.T("Ачивки"), _nav.Section == PanelSection.Achievements));
            TopTabs.Children.Add(Pill(UiText.T("Полезное"), _nav.Section == PanelSection.Useful));
            if (_nav.Section == PanelSection.Useful)
            {
                Tabs.Children.Add(Pill(UiText.T("Карты"), _nav.Useful == UsefulTab.Maps));
                Tabs.Children.Add(Pill(UiText.T("Путеводители"), _nav.Useful == UsefulTab.Guides));
            }
            else if (_nav.Section == PanelSection.Achievements)
            {
                foreach (var filter in PanelNavigator.FilterOrder)
                {
                    var count = PanelNavigator.Rows(game, filter).Count;
                    Tabs.Children.Add(Pill($"{PanelNavigator.FilterTitle(filter)}  {count}", filter == _nav.Filter));
                }
            }
        }

        Cards.Children.Clear();
        _selected = null;
        if (_nav.Library)
            Cards.Children.Add(LibraryGrid());
        else if (_nav.Section == PanelSection.Overview)
            Cards.Children.Add(OverviewPane());
        else if (_cards.Count == 0)
        {
            Cards.Children.Add(Label(
                _nav.Filter == PanelFilter.NotObtained ? "Все достижения получены" : "Нет достижений",
                16, true));
        }
        else
        {
            for (var i = 0; i < _cards.Count; i++)
            {
                var visual = AchievementVisual(_cards[i], i == _nav.Index);
                Cards.Children.Add(visual);
                if (i == _nav.Index)
                    _selected = visual;
            }
        }

        RenderDetails(game);
        RefreshGameArt();
        RenderLibraryActions();
        Hints.Text = HintText();
        var offset = _nav.Scroll * DetailLine;
        var link = _nav.LinkIndex;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            CardScroll.ScrollToHorizontalOffset(0);
            DetailScroll.ScrollToHorizontalOffset(0);
            if (!_nav.Library && _nav.Pane == PanelPane.Details)
                DetailScroll.ScrollToVerticalOffset(offset);
            if (link >= 0 && link < _linkHosts.Count && _nav.Pane == PanelPane.Details)
                _linkHosts[link].BringIntoView();
            else
                _selected?.BringIntoView();
        }));
    }

    private void PaintPanes()
    {
        var listOn = _nav.Pane == PanelPane.List;
        ListPane.BorderBrush = new SolidColorBrush(listOn ? Colors.White : Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
        ListPane.Background = new SolidColorBrush(listOn ? Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF) : Colors.Transparent);
        DetailPane.BorderBrush = new SolidColorBrush(listOn ? Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF) : Colors.White);
        DetailPane.Background = new SolidColorBrush(listOn ? Colors.Transparent : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
    }

    private void ApplyDetailScroll()
    {
        var offset = _nav.Scroll * DetailLine;
        DetailScroll.ScrollToHorizontalOffset(0);
        DetailScroll.ScrollToVerticalOffset(offset);
    }

    private void RenderDetails(GameAchievementList? game)
    {
        Detail.Children.Clear();
        _focus.Clear();
        _linkHosts.Clear();
        if (_nav.Library || game == null)
            return;
        if (_nav.Section == PanelSection.Overview)
        {
            Detail.Children.Add(OverviewDetail());
            return;
        }
        if (_nav.Section == PanelSection.Useful)
        {
            RenderUseful(game);
            return;
        }

        if (_cards.Count == 0 || _cards[Math.Clamp(_nav.Index, 0, _cards.Count - 1)].Achievement == null)
        {
            Detail.Children.Add(Label(
                _nav.Filter == PanelFilter.NotObtained ? "Все достижения получены" : "Нет достижений",
                22, true));
            AddCollect(game, gameWide: true);
            return;
        }

        var card = _cards[_nav.Index];
        var row = card.Achievement!;
        var icon = new Image
        {
            Width = 128,
            Height = 128,
            Margin = new Thickness(0, 0, 0, 16),
            Stretch = Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left
        };
        icon.Source = AchievementRowView.LoadIcon(AchievementRowView.ChooseIconPath(row));
        icon.Opacity = row.Earned || !string.IsNullOrEmpty(row.IconGrayPath) ? 1 : 0.45;
        Detail.Children.Add(icon);
        Detail.Children.Add(Label(card.Title, 28, true));
        if (!string.IsNullOrEmpty(card.Subtitle))
            Detail.Children.Add(Label(card.Subtitle, 16, false));
        if (!string.IsNullOrEmpty(card.Detail))
            Detail.Children.Add(Label(card.Detail, 15, true));
        AddScreenshot(card);

        StrategeAchievementTips? tips = null;
        var cached = StrategeTipService.Current?.Cache.Load(game.AppId);
        cached?.Achievements.TryGetValue(row.ApiName, out tips);
        if (tips == null || tips.Tips.Count == 0)
        {
            Detail.Children.Add(Label("Подсказок в кэше нет.", 15, false));
            AddCollect(game, gameWide: !GameHasTips(game));
            return;
        }

        foreach (var tip in Flatten(tips.Tips))
            Detail.Children.Add(TipVisual(tip));
    }

    private void AddScreenshot(OverlayCard card)
    {
        if (string.IsNullOrEmpty(card.ScreenshotPath))
            return;

        var image = new Image
        {
            MaxHeight = 280,
            Margin = new Thickness(0, 8, 0, 12),
            Stretch = Stretch.Uniform,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left
        };
        ShowFrozen(image, card.ScreenshotPath, 960);
        var host = FocusHost(image, _keyboard ? "Enter — на весь экран" : "A — на весь экран", card.ScreenshotPath, browser: false);
        host.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            ShowViewer(card.ScreenshotPath);
        };
        Detail.Children.Add(host);
    }

    private void AddCollect(GameAchievementList game, bool gameWide)
    {
        if (!_tipsEnabled)
        {
            Detail.Children.Add(Label("Загрузка подсказок выключена в настройках.", 15, false));
            return;
        }

        if (!gameWide)
            return;

        var button = Chrome(Label("Собрать подсказки", 18, true), false, double.NaN);
        button.Cursor = System.Windows.Input.Cursors.Hand;
        button.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            CollectTips();
        };
        Detail.Children.Add(button);
    }

    public static int LibraryColumns(bool useGameBackground) => useGameBackground ? 3 : 4;

    private int LibraryColumnCount() => LibraryColumns(_useGameBackground);

    private UIElement LibraryGrid()
    {
        if (_useGameBackground)
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = LibraryColumns(true) };
            for (var i = 0; i < _cards.Count; i++)
            {
                var selected = i == _nav.Index;
                if (_cards[i].Game == null)
                    continue;
                var tile = CoverTile(_cards[i], selected);
                if (_cards[i].Game != null)
                    BindLibraryPointer(tile, i, _cards[i].Game!.AppId);
                if (selected)
                    _selected = tile;
                grid.Children.Add(tile);
            }

            return grid;
        }

        var wrap = new WrapPanel();
        for (var i = 0; i < _cards.Count; i++)
        {
            var selected = i == _nav.Index;
            var card = _cards[i];
            var body = new StackPanel();
            body.Children.Add(Label(card.Title, 16, true));
            body.Children.Add(Label(card.Subtitle, 12, false));

            var border = Chrome(body, selected, 280);
            if (card.Game != null)
                BindLibraryPointer(border, i, card.Game.AppId);
            if (selected)
                _selected = border;
            wrap.Children.Add(border);
        }

        return wrap;
    }

    private Border CoverTile(OverlayCard card, bool selected)
    {
        var game = card.Game!;
        var frame = new Grid { MinHeight = 120 };
        var cover = new Image
        {
            Stretch = Stretch.UniformToFill,
            Tag = game.AppId
        };
        var cached = _backgrounds.ExistingHeader(game.AppId);
        if (cached != null)
            cover.Source = LoadArt(cached);
        else
            _ = LoadHeaderAsync(game.AppId, cover);

        frame.Children.Add(cover);
        var footer = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Padding = new Thickness(12, 18, 12, 8),
            Background = new LinearGradientBrush(
                Color.FromArgb(0, 0x08, 0x0A, 0x10),
                Color.FromArgb(0xE0, 0x08, 0x0A, 0x10),
                90)
        };
        var text = new StackPanel();
        var title = Label(card.Title, 15, true);
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Children.Add(title);
        text.Children.Add(Label($"{game.EarnedCount} / {game.TotalCount}", 12, false));
        footer.Child = text;
        frame.Children.Add(footer);

        var tile = new Border
        {
            CornerRadius = new CornerRadius(12),
            Margin = new Thickness(0, 0, 14, 14),
            BorderThickness = new Thickness(selected ? 3 : 1),
            BorderBrush = new SolidColorBrush(selected ? Colors.White : Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x10, 0x12, 0x18)),
            ClipToBounds = true,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            Child = frame
        };
        tile.SizeChanged += (_, _) =>
        {
            if (tile.ActualWidth > 0)
                frame.Height = Math.Max(80, tile.ActualWidth * 215 / 460);
        };
        RoundClip(tile, 12);
        return tile;
    }

    private static void RoundClip(FrameworkElement element, double radius)
    {
        element.SizeChanged += (_, _) =>
        {
            if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
                return;
            element.Clip = new RectangleGeometry(
                new Rect(0, 0, element.ActualWidth, element.ActualHeight),
                radius,
                radius);
        };
    }

    private async Task LoadHeaderAsync(string appId, Image cover)
    {
        try
        {
            var path = await _backgrounds.EnsureHeaderAsync(appId, enabled: true).ConfigureAwait(false);
            if (path == null)
                return;
            await Dispatcher.InvokeAsync(() =>
            {
                if (cover.Tag as string == appId)
                    cover.Source = LoadArt(path);
            });
        }
        catch (Exception ex)
        {
            Logger.Error($"Game header {appId}: {ex}");
        }
    }

    private static BitmapImage? LoadArt(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            Logger.Error($"Game artwork: {ex}");
            return null;
        }
    }

    private FrameworkElement AchievementVisual(OverlayCard card, bool selected)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconSlot = new Grid { Width = 64, Height = 64, Margin = new Thickness(0, 0, 16, 0) };
        var icon = new Image { Stretch = card.Kind == "source" ? Stretch.Uniform : Stretch.UniformToFill };
        if (card.Kind == "source")
            icon.Source = SourceLogos.For(card.Payload);
        else if (card.Achievement != null)
        {
            icon.Source = AchievementRowView.LoadIcon(AchievementRowView.ChooseIconPath(card.Achievement));
            icon.Opacity = card.Achievement.Earned || !string.IsNullOrEmpty(card.Achievement.IconGrayPath) ? 1 : 0.45;
        }

        iconSlot.Children.Add(icon);
        if (!string.IsNullOrEmpty(card.ScreenshotPath))
        {
            iconSlot.Children.Add(new TextBlock
            {
                Text = "\uE114",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 14,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Foreground = Brushes.White
            });
        }

        Grid.SetColumn(iconSlot, 0);
        var text = new StackPanel();
        text.Children.Add(Label(card.Title, 18, true));
        if (!string.IsNullOrEmpty(card.Subtitle))
            text.Children.Add(Label(card.Subtitle, 14, false));
        if (!string.IsNullOrEmpty(card.Detail))
            text.Children.Add(Label(card.Detail, 13, false));
        Grid.SetColumn(text, 1);
        row.Children.Add(iconSlot);
        row.Children.Add(text);
        return Chrome(row, selected, double.NaN);
    }

    private UIElement TipVisual(StrategeTip tip)
    {
        var line = TipLineView.From(tip);
        var avatar = new Image { Width = 28, Height = 28, Stretch = Stretch.UniformToFill };
        var avatarBox = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 8, 0),
            Visibility = Visibility.Collapsed,
            Child = avatar
        };
        line.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(TipLineView.Avatar) && line.Avatar != null)
            {
                avatar.Source = line.Avatar;
                avatarBox.Visibility = Visibility.Visible;
            }
        };
        var header = new DockPanel();
        header.Children.Add(avatarBox);
        var who = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
        who.Inlines.Add(new System.Windows.Documents.Run(line.Author) { FontWeight = FontWeights.SemiBold });
        who.Inlines.Add(new System.Windows.Documents.Run(line.Meta));
        header.Children.Add(who);

        var body = new StackPanel { Margin = line.Indent };
        body.Children.Add(header);
        foreach (var fragment in line.Fragments)
            body.Children.Add(FragmentVisual(fragment));
        _ = line.LoadImagesAsync();
        return body;
    }

    private UIElement FragmentVisual(TipFragmentView fragment)
    {
        var stack = new StackPanel { Margin = new Thickness(36, 2, 0, 6) };
        if (fragment.Kind == "text")
            stack.Children.Add(Label(fragment.Text, 14, false));
        else if (fragment.Kind == "link")
            stack.Children.Add(LinkVisual(fragment));
        else if (fragment.Kind == "spoiler")
        {
            stack.Children.Add(Label("Спойлер", 12, true));
            stack.Children.Add(Label(fragment.Text, 14, false));
        }
        else if (fragment.Kind == "image")
        {
            var image = new Image
            {
                MaxHeight = 280,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left
            };
            fragment.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(TipFragmentView.Image) && fragment.Image != null)
                    image.Source = fragment.Image;
            };
            var value = fragment.OpenUrl ?? "";
            var host = FocusHost(image, _keyboard ? "Enter — на весь экран" : "A — на весь экран", value, browser: false);
            host.MouseLeftButtonUp += (_, args) =>
            {
                args.Handled = true;
                var open = fragment.OpenUrl;
                if (!string.IsNullOrEmpty(open))
                    ShowViewer(open);
            };
            stack.Children.Add(host);
        }

        return stack;
    }

    private Border LinkVisual(TipFragmentView fragment)
    {
        var url = fragment.Url ?? "";
        var caption = new StackPanel();
        caption.Children.Add(new TextBlock
        {
            Text = string.IsNullOrEmpty(fragment.Text) ? url : fragment.Text,
            FontSize = 15,
            Foreground = new SolidColorBrush(Color.FromRgb(0x7E, 0xB6, 0xFF)),
            TextWrapping = TextWrapping.Wrap,
            TextDecorations = System.Windows.TextDecorations.Underline
        });
        var host = FocusHost(caption, _keyboard ? "Enter — открыть ссылку" : "A — открыть ссылку", url, browser: true);
        host.MouseLeftButtonUp += (_, args) =>
        {
            args.Handled = true;
            if (string.IsNullOrWhiteSpace(url))
                return;
            AchievementLinks.Open(url);
            Dismissed?.Invoke();
        };
        return host;
    }

    private Border FocusHost(UIElement child, string hintText, string value, bool browser)
    {
        var index = _focus.Count;
        _focus.Add(new DetailFocus(browser, value));
        var hint = new TextBlock
        {
            FontSize = 12,
            Opacity = 0.8,
            Foreground = Brushes.White,
            Text = hintText,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 2, 0, 0)
        };
        var stack = new StackPanel();
        stack.Children.Add(child);
        stack.Children.Add(hint);
        var host = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 4, 8, 4),
            Margin = new Thickness(0, 2, 0, 2),
            BorderThickness = new Thickness(2),
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = stack,
            Tag = hint
        };
        _linkHosts.Add(host);
        PaintLinkHost(index);
        return host;
    }

    private void PaintLinkFocus()
    {
        for (var i = 0; i < _linkHosts.Count; i++)
            PaintLinkHost(i);
        Hints.Text = HintText();
    }

    private void PaintLinkHost(int index)
    {
        if (index < 0 || index >= _linkHosts.Count)
            return;
        var focused = _nav.Pane == PanelPane.Details && _nav.LinkIndex == index;
        var host = _linkHosts[index];
        host.BorderBrush = focused ? Brushes.White : Brushes.Transparent;
        host.Background = focused
            ? new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF))
            : Brushes.Transparent;
        if (host.Tag is TextBlock hint)
            hint.Visibility = focused ? Visibility.Visible : Visibility.Collapsed;
    }

    private string HeaderMeta(GameAchievementList game)
    {
        var parts = new List<string>();
        var seconds = PlaytimeFile.Read(_savesRoots, game.AppId);
        if (seconds != null)
            parts.Add(PlaytimeFile.HeaderLabel(seconds.Value));
        var hltb = UsefulStore.Load(_usefulRoot, game.AppId).Hltb;
        if (hltb != null)
            parts.Add(hltb.Compact());
        return string.Join("   ", parts);
    }

    private List<OverlayCard> UsefulList()
    {
        if (_nav.Useful == UsefulTab.Maps)
        {
            return LinkTemplates.MapSources.Select(source => new OverlayCard
            {
                Title = SourceTitle(source),
                Kind = "source",
                Payload = source
            }).ToList();
        }

        return LinkTemplates.GuideSources.Select(source => new OverlayCard
        {
            Title = SourceTitle(source),
            Kind = "source",
            Payload = source
        }).ToList();
    }

    private void RenderUseful(GameAchievementList game)
    {
        var card = _cards.Count == 0 ? null : _cards[Math.Clamp(_nav.Index, 0, _cards.Count - 1)];
        var source = card?.Payload ?? "";
        var doc = UsefulStore.Load(_usefulRoot, game.AppId);
        var fields = new LinkFields(game.GameName, game.AppId, "");
        if (_nav.Useful == UsefulTab.Maps)
        {
            var maps = source == LinkTemplates.MapMaster ? doc.MapMaster : doc.MapGenie;
            if (maps.Count == 0)
                maps = [new MapCard { Title = card?.Title ?? source, Url = LinkTemplates.Resolve(_linkTemplates, _linkOverrides, game.AppId, source, fields) }];
            var grid = new WrapPanel();
            for (var i = 0; i < maps.Count; i++)
            {
                var map = maps[i];
                var body = new StackPanel { Width = 220 };
                if (!string.IsNullOrEmpty(map.LocalImage) && File.Exists(map.LocalImage))
                {
                    var image = new Image { Height = 110, Stretch = Stretch.UniformToFill };
                    image.Source = WebpImages.Load(map.LocalImage, 320);
                    body.Children.Add(image);
                }
                body.Children.Add(Label(map.Title, 15, true));
                var host = FocusHost(body, _keyboard ? "Enter — открыть" : "A — открыть", map.Url, browser: true);
                host.MouseLeftButtonUp += (_, args) =>
                {
                    args.Handled = true;
                    AchievementLinks.Open(map.Url);
                    Dismissed?.Invoke();
                };
                grid.Children.Add(host);
            }
            Detail.Children.Add(grid);
        }
        else
        {
            var guides = doc.Guides.Where(item => string.IsNullOrEmpty(source) || item.Source == source).ToList();
            if (guides.Count == 0 && !string.IsNullOrEmpty(source))
                guides.Add(new GuideCard { Title = card?.Title ?? source, Url = LinkTemplates.Resolve(_linkTemplates, _linkOverrides, game.AppId, source, fields), Source = source });
            foreach (var guide in guides)
            {
                var text = string.IsNullOrEmpty(guide.Date) ? guide.Title : guide.Title + " — " + guide.Date;
                var host = FocusHost(Label(text, 16, true), _keyboard ? "Enter — открыть" : "A — открыть", guide.Url, browser: true);
                host.MouseLeftButtonUp += (_, args) =>
                {
                    args.Handled = true;
                    AchievementLinks.Open(guide.Url);
                    Dismissed?.Invoke();
                };
                Detail.Children.Add(host);
            }
        }

        var collect = Chrome(Label(UiText.T("Собрать"), 16, true), false, double.NaN);
        collect.Cursor = System.Windows.Input.Cursors.Hand;
        collect.MouseLeftButtonUp += async (_, args) =>
        {
            args.Handled = true;
            try
            {
                await UsefulCollector.CollectAsync(
                    _usefulRoot,
                    game.AppId,
                    fields,
                    _linkTemplates,
                    _linkOverrides,
                    _firecrawlKey,
                    webView: WebViewHtmlFetcher.Shared,
                    useWebViewFallback: _useWebViewFallback,
                    useJinaReaderFallback: _useJinaReaderFallback);
            }
            catch (Exception ex)
            {
                Logger.Warn($"Useful collect: {ex.Message}");
            }
            Render();
        };
        Detail.Children.Add(collect);
    }

    private List<OverlayCard> BuildCards()
    {
        if (_nav.Library)
            return LibraryCards();
        if (_nav.Section == PanelSection.Overview)
            return new List<OverlayCard>();
        if (_nav.Section == PanelSection.Useful)
            return UsefulList();

        var game = CurrentGame();
        if (game == null)
            return new List<OverlayCard>();

        var cards = PanelNavigator.Rows(game, _nav.Filter).Select(row =>
        {
            var title = string.IsNullOrEmpty(row.DisplayName) ? row.ApiName : row.DisplayName;
            return new OverlayCard
            {
                Title = title,
                Subtitle = row.Description,
                Detail = AchievementCatalog.FormatDetail(row),
                Kind = "achievement",
                Achievement = row,
                ScreenshotPath = row.Earned
                    ? UnlockScreenshot.FindNewest(_screenshotRoot, game.AppId, title, row.EnglishName, row.ApiName)
                    : null
            };
        }).ToList();

        return cards;
    }

    private List<OverlayCard> LibraryCards()
        => ShelfGames(_nav.Shelf).Select(item => new OverlayCard
        {
            Title = item.GameName,
            Subtitle = item.Summary,
            Kind = "game",
            Game = item
        }).ToList();

    private static string SourceTitle(string source) => source switch
    {
        LinkTemplates.MapGenie => "MapGenie",
        LinkTemplates.MapMaster => "MapMaster",
        LinkTemplates.PowerPyx => "PowerPyx",
        LinkTemplates.StopGame => "StopGame",
        LinkTemplates.Playground => "Playground",
        _ => source
    };

    private static bool GameHasTips(GameAchievementList game)
    {
        var cached = StrategeTipService.Current?.Cache.Load(game.AppId);
        return cached != null && cached.Achievements.Values.Any(tips => tips.Tips.Count > 0);
    }

    private static IEnumerable<StrategeTip> Flatten(IEnumerable<StrategeTip> tips)
    {
        foreach (var tip in tips)
        {
            yield return tip;
            foreach (var reply in Flatten(tip.Replies))
                yield return reply;
        }
    }

    private GameAchievementList? CurrentGame() => _nav.Library ? null : _game;

    private static Border Chrome(UIElement child, bool selected, double width)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(16, 12, 16, 12),
            Margin = new Thickness(0, 0, 12, 10),
            Background = new SolidColorBrush(selected ? Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(selected ? 2 : 1),
            BorderBrush = new SolidColorBrush(selected ? Colors.White : Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
            ClipToBounds = true,
            Child = child
        };
        if (!double.IsNaN(width))
            border.Width = width;
        return border;
    }

    private static Border Pill(string text, bool selected) => new()
    {
        CornerRadius = new CornerRadius(16),
        Padding = new Thickness(16, 7, 16, 7),
        Margin = new Thickness(0, 0, 8, 0),
        Background = new SolidColorBrush(selected ? Colors.White : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
        Child = new TextBlock
        {
            Text = text,
            FontSize = 15,
            Foreground = selected ? Brushes.Black : Brushes.White
        }
    };

    private static TextBlock Label(string text, double size, bool bold) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = Brushes.White,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 4),
        Opacity = bold ? 1 : 0.82
    };

    private string HintText()
    {
        if (_powerDialogOpen)
        {
            if (_keyboard)
                return "X — выключить компьютер    Y — спящий режим    Esc — отмена";
            return "X — выключить компьютер    Y — спящий режим    B — отмена";
        }

        if (!_nav.Library && _nav.Section == PanelSection.Useful && _nav.Pane == PanelPane.Details)
        {
            var usefulSections = _fromLibrary ? "1/2/3" : "1/2";
            if (_keyboard)
                return "стрелки — карта    Enter — открыть    ← или Esc — к списку    " + usefulSections + " — раздел";
            return "крестовина — карта    A — открыть    ← или B — к списку    L2/R2 — раздел";
        }

        if (!_nav.Library && _nav.Pane == PanelPane.Details)
        {
            var detailSections = _fromLibrary ? "1/2/3" : "1/2";
            if (_keyboard)
                return "↑↓ — прокрутка    PgUp / PgDn — страница    Tab — ссылки    Enter — открыть    ← или Esc — к списку    " + detailSections + " — раздел";
            return "↑↓ и правый стик — прокрутка    PgUp / PgDn — страница    Y — ссылки    A — открыть    ← или B — к списку    L2/R2 — раздел";
        }

        if (!_nav.Library)
        {
            var back = _fromLibrary
                ? (_keyboard ? "Esc — к играм" : "B — к играм")
                : (_keyboard ? "Esc — закрыть" : "B — закрыть");
            var sections = _fromLibrary ? "1/2/3" : "1/2";
            if (_nav.Section == PanelSection.Overview)
            {
                if (_keyboard)
                    return "← → — медиа    Enter — открыть медиа    X — играть    " + sections + " — раздел    " + back;
                return "крестовина — медиа    A — открыть медиа    X — играть    L2/R2 — раздел    " + back;
            }

            if (_keyboard)
                return "↑↓ — выбор    Enter или → — подсказки    Q / E — фильтр    " + sections + " — раздел    " + back;
            return "↑↓ — выбор    A или → — подсказки    L1 / R1 — фильтр    L2/R2 — раздел    " + back;
        }

        if (_keyboard)
            return "Enter — открыть    Esc — закрыть    Q / E — страница    стрелки — выбор";
        return "A — открыть    B — закрыть    LB / RB — страница    стик — выбор";
    }

    private void PlayEntrance()
    {
        Scrim.Opacity = 0;
        Panel.Opacity = 0;
        Scrim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        Panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)));
        PanelShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(28, 0, TimeSpan.FromMilliseconds(260)));
    }
}
