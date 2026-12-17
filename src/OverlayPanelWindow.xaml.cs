using System.Diagnostics;
using System.IO;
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
    private readonly IReadOnlyList<GameAchievementList> _games;
    private readonly string _screenshotRoot;
    private readonly bool _tipsEnabled;
    private readonly int _libraryColumns = 4;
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

    public OverlayPanelWindow(IReadOnlyList<GameAchievementList> games, GameAchievementList? foreground, string screenshotRoot, bool tipsEnabled)
    {
        _games = AchievementCatalog.SortGames(games);
        _screenshotRoot = screenshotRoot;
        _tipsEnabled = tipsEnabled;
        InitializeComponent();
        if (foreground == null)
        {
            _nav = new PanelNav(true, PanelTab.Achievements, 0, 0);
            _fromLibrary = true;
        }
        else
        {
            _game = foreground;
            _nav = new PanelNav(false, PanelTab.Achievements, 0, 0);
        }

        Loaded += (_, _) => PlayEntrance();
        PreviewKeyDown += OnKey;
        Render();
    }

    public bool Library => _nav.Library;

    public event Action? Dismissed;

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
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException)
        {
            Logger.Warn($"Panel backdrop: {ex.Message}");
        }
    }

    public void Apply(PanelCommand command)
    {
        if (_viewerOpen)
        {
            if (command is PanelCommand.Back or PanelCommand.Left)
                HideViewer();
            return;
        }

        var previous = _nav;
        var count = _cards.Count;
        var columns = _nav.Library ? _libraryColumns : 1;
        var move = PanelNavigator.Apply(_nav, command, count, columns, _fromLibrary, DetailMaxScroll(), _focus.Count, PageSize());
        if (move.Close)
        {
            Dismissed?.Invoke();
            return;
        }

        _nav = move.Nav;
        if (_nav.Library)
            _game = null;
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
        Hints.Text = HintText();
    }

    public void NoteGamepad()
    {
        _keyboard = false;
        Hints.Text = HintText();
    }

    private void OnKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        NoteKeyboard();
        var command = e.Key switch
        {
            System.Windows.Input.Key.Left => PanelCommand.Left,
            System.Windows.Input.Key.Right => PanelCommand.Right,
            System.Windows.Input.Key.Up => PanelCommand.Up,
            System.Windows.Input.Key.Down => PanelCommand.Down,
            System.Windows.Input.Key.Enter => PanelCommand.Confirm,
            System.Windows.Input.Key.Escape => PanelCommand.Back,
            System.Windows.Input.Key.Q => PanelCommand.PreviousTab,
            System.Windows.Input.Key.E => PanelCommand.NextTab,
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
        if (_nav.Index < 0 || _nav.Index >= _cards.Count)
            return;
        var card = _cards[_nav.Index];
        switch (card.Kind)
        {
            case "game" when card.Game != null:
                _libraryIndex = _nav.Index;
                _game = card.Game;
                _fromLibrary = true;
                _nav = new PanelNav(false, PanelTab.Achievements, 0, 0);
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
        Viewer.Visibility = Visibility.Collapsed;
        ViewerImage.Source = null;
    }

    private void CloseViewer(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        HideViewer();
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
        _cards = BuildCards();
        if (_cards.Count == 0)
            _nav = _nav with { Index = 0 };
        else if (_nav.Index >= _cards.Count)
            _nav = _nav with { Index = _cards.Count - 1 };

        var game = CurrentGame();
        if (_nav.Library)
        {
            TitleText.Text = "Библиотека";
            SubtitleText.Text = "Игры по последнему открытию";
            PercentText.Text = "";
            ProgressText.Text = $"{_games.Count}";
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
            SubtitleText.Text = "";
            PercentText.Text = $"{percent}%";
            ProgressText.Text = game.Summary;
            Progress.Value = game.TotalCount == 0 ? 0 : (double)game.EarnedCount / game.TotalCount;
            Panel.VerticalAlignment = VerticalAlignment.Stretch;
            DetailColumn.Width = new GridLength(2, GridUnitType.Star);
            DetailPane.Visibility = Visibility.Visible;
            ListPane.Margin = new Thickness(0, 0, 16, 0);
            PaintPanes();
        }

        Tabs.Children.Clear();
        if (game != null)
        {
            foreach (var filter in PanelNavigator.FilterOrder)
            {
                var count = PanelNavigator.Rows(game, filter).Count;
                Tabs.Children.Add(Pill($"{PanelNavigator.FilterTitle(filter)}  {count}", filter == _nav.Filter));
            }
        }

        Cards.Children.Clear();
        _selected = null;
        if (_nav.Library)
            Cards.Children.Add(LibraryGrid());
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

    private UIElement LibraryGrid()
    {
        var wrap = new WrapPanel();
        for (var i = 0; i < _cards.Count; i++)
        {
            var selected = i == _nav.Index;
            var card = _cards[i];
            var body = new StackPanel();
            body.Children.Add(Label(card.Title, 16, true));
            body.Children.Add(Label(card.Subtitle, 12, false));

            var border = Chrome(body, selected, 280);
            if (selected)
                _selected = border;
            wrap.Children.Add(border);
        }

        return wrap;
    }

    private FrameworkElement AchievementVisual(OverlayCard card, bool selected)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconSlot = new Grid { Width = 64, Height = 64, Margin = new Thickness(0, 0, 16, 0) };
        var icon = new Image { Stretch = Stretch.UniformToFill };
        if (card.Achievement != null)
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

    private List<OverlayCard> BuildCards()
    {
        if (_nav.Library)
            return LibraryCards();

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
        => _games.Select(item => new OverlayCard
        {
            Title = item.GameName,
            Subtitle = item.Summary,
            Kind = "game",
            Game = item
        }).ToList();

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
        if (!_nav.Library && _nav.Pane == PanelPane.Details)
        {
            if (_keyboard)
                return "↑↓ — прокрутка    PgUp / PgDn — страница    Tab — ссылки и картинки    Enter — открыть    ← или Esc — к списку";
            return "↑↓ — прокрутка    LT / RT — страница    Y — ссылки и картинки    A — открыть    ← или B — к списку";
        }

        if (!_nav.Library)
        {
            var back = _fromLibrary
                ? (_keyboard ? "Esc — к играм" : "B — к играм")
                : (_keyboard ? "Esc — закрыть" : "B — закрыть");
            if (_keyboard)
                return "↑↓ — выбор    Enter или → — подсказки    Q / E — фильтр    " + back;
            return "↑↓ — выбор    A или → — подсказки    L1 / R1 — фильтр    " + back;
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
