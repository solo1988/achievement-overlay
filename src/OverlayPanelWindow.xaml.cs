using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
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
}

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
    private List<OverlayCard> _cards = new();
    private FrameworkElement? _selected;

    public OverlayPanelWindow(IReadOnlyList<GameAchievementList> games, GameAchievementList? foreground, string screenshotRoot, bool tipsEnabled)
    {
        _games = games;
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
        var count = _cards.Count;
        var columns = _nav.Library ? _libraryColumns : 1;
        var move = PanelNavigator.Apply(_nav, command, count, columns, _fromLibrary, 40);
        if (move.Close)
        {
            Dismissed?.Invoke();
            return;
        }

        _nav = move.Nav;
        if (_nav.Library)
            _game = null;
        if (move.Confirm && command == PanelCommand.Confirm)
            ActivateCard();
        Render();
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
            case "collect" when _game != null && _tipsEnabled && StrategeTipService.Current != null:
                StrategeTipService.Current.BeginCollect(_game.AppId, _game.GameName, TipSession.Names(_game));
                break;
            case "achievement":
                _nav = _nav with { Expanded = !_nav.Expanded };
                break;
        }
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
            _nav = _nav with { Index = 0, Expanded = false };
        else if (_nav.Index >= _cards.Count)
            _nav = _nav with { Index = _cards.Count - 1 };

        var game = CurrentGame();
        if (_nav.Library)
        {
            TitleText.Text = "Библиотека";
            SubtitleText.Text = "Выберите игру";
            PercentText.Text = "";
            ProgressText.Text = $"{_games.Count}";
            Progress.Value = 0;
            Panel.VerticalAlignment = VerticalAlignment.Stretch;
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
        }

        Tabs.Children.Clear();
        if (_nav.Library)
        {
            foreach (PanelTab tab in Enum.GetValues<PanelTab>())
                Tabs.Children.Add(Pill(PanelNavigator.TabTitle(tab), tab == _nav.Tab));
        }
        else if (game != null)
        {
            foreach (PanelFilter filter in Enum.GetValues<PanelFilter>())
            {
                var count = PanelNavigator.Rows(game, filter).Count;
                Tabs.Children.Add(Pill($"{PanelNavigator.FilterTitle(filter)}  {count}", filter == _nav.Filter));
            }
        }

        Cards.Children.Clear();
        _selected = null;
        if (_nav.Library)
            Cards.Children.Add(LibraryGrid());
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

        Hints.Text = HintText();
        if (_selected != null)
            Dispatcher.BeginInvoke(new Action(() => _selected.BringIntoView()));
    }

    private UIElement LibraryGrid()
    {
        var wrap = new WrapPanel();
        for (var i = 0; i < _cards.Count; i++)
        {
            var selected = i == _nav.Index;
            var card = _cards[i];
            var body = new StackPanel();
            if (_nav.Tab == PanelTab.Achievements || card.Kind == "game")
            {
                body.Children.Add(Label(card.Title, 16, true));
                body.Children.Add(Label(card.Subtitle, 12, false));
            }
            else
            {
                body.Children.Add(Label(card.Title, 15, true));
                if (!string.IsNullOrEmpty(card.Subtitle))
                    body.Children.Add(Label(card.Subtitle, 12, false));
            }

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

        var icon = new Image
        {
            Width = 64,
            Height = 64,
            Margin = new Thickness(0, 0, 16, 0),
            Stretch = Stretch.UniformToFill
        };
        if (card.Achievement != null)
        {
            var source = AchievementRowView.LoadIcon(AchievementRowView.ChooseIconPath(card.Achievement));
            icon.Source = source;
            icon.Opacity = card.Achievement.Earned || !string.IsNullOrEmpty(card.Achievement.IconGrayPath) ? 1 : 0.45;
        }

        Grid.SetColumn(icon, 0);
        var text = new StackPanel();
        text.Children.Add(Label(card.Title, 18, true));
        if (!string.IsNullOrEmpty(card.Subtitle))
            text.Children.Add(Label(card.Subtitle, 14, false));
        if (!string.IsNullOrEmpty(card.Detail))
            text.Children.Add(Label(card.Detail, 13, false));
        if (selected && _nav.Expanded && card.Kind == "achievement" && card.Achievement != null)
            text.Children.Add(ExpandedTips(card.Achievement));
        Grid.SetColumn(text, 1);
        row.Children.Add(icon);
        row.Children.Add(text);
        return Chrome(row, selected, double.NaN);
    }

    private UIElement ExpandedTips(AchievementRow row)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var game = CurrentGame();
        StrategeAchievementTips? tips = null;
        if (game != null)
        {
            var cached = StrategeTipService.Current?.Cache.Load(game.AppId);
            cached?.Achievements.TryGetValue(row.ApiName, out tips);
        }

        if (tips == null || tips.Tips.Count == 0)
        {
            stack.Children.Add(Label(_tipsEnabled
                ? "Подсказок в кэше нет. Выберите «Собрать подсказки»."
                : "Загрузка подсказок выключена в настройках.", 14, false));
            return stack;
        }

        foreach (var tip in Flatten(tips.Tips))
            stack.Children.Add(TipVisual(tip));
        return stack;
    }

    private static UIElement TipVisual(StrategeTip tip)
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

    private static UIElement FragmentVisual(TipFragmentView fragment)
    {
        var stack = new StackPanel { Margin = new Thickness(36, 2, 0, 6) };
        if (fragment.Kind == "text")
            stack.Children.Add(Label(fragment.Text, 14, false));
        else if (fragment.Kind == "link")
        {
            var link = new TextBlock
            {
                Text = fragment.Text,
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0x7E, 0xB6, 0xFF)),
                TextWrapping = TextWrapping.Wrap
            };
            stack.Children.Add(link);
        }
        else if (fragment.Kind == "spoiler")
        {
            stack.Children.Add(Label("Спойлер", 12, true));
            stack.Children.Add(Label(fragment.Text, 14, false));
        }
        else if (fragment.Kind == "image")
        {
            var image = new Image { MaxWidth = 420, Stretch = Stretch.Uniform, HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
            fragment.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(TipFragmentView.Image) && fragment.Image != null)
                    image.Source = fragment.Image;
            };
            stack.Children.Add(image);
        }

        return stack;
    }

    private List<OverlayCard> BuildCards()
    {
        if (_nav.Library)
            return LibraryCards();

        var game = CurrentGame();
        if (game == null)
            return new List<OverlayCard>();

        var cards = PanelNavigator.Rows(game, _nav.Filter).Select(row => new OverlayCard
        {
            Title = string.IsNullOrEmpty(row.DisplayName) ? row.ApiName : row.DisplayName,
            Subtitle = row.Description,
            Detail = AchievementCatalog.FormatDetail(row),
            Kind = "achievement",
            Achievement = row
        }).ToList();

        if (_tipsEnabled && !GameHasTips(game))
        {
            cards.Add(new OverlayCard
            {
                Title = "Собрать подсказки",
                Subtitle = "stratege.ru",
                Kind = "collect"
            });
        }

        return cards;
    }

    private List<OverlayCard> LibraryCards()
    {
        var game = _game;
        if (_nav.Tab == PanelTab.Achievements || game == null)
        {
            return _games.Select(item => new OverlayCard
            {
                Title = item.GameName,
                Subtitle = item.Summary,
                Kind = "game",
                Game = item
            }).ToList();
        }

        if (_nav.Tab == PanelTab.Screenshots)
        {
            var folder = Path.Combine(_screenshotRoot, game.AppId);
            var shots = new List<OverlayCard>
            {
                new() { Title = "Открыть папку", Subtitle = folder, Kind = "folder", Payload = folder }
            };
            if (Directory.Exists(folder))
            {
                foreach (var file in Directory.GetFiles(folder, "*.png").OrderByDescending(File.GetLastWriteTimeUtc).Take(24))
                    shots.Add(new OverlayCard { Title = Path.GetFileName(file), Kind = "shot", Payload = file });
            }

            return shots;
        }

        return new List<OverlayCard>
        {
            new()
            {
                Title = _tipsEnabled ? "Собрать подсказки" : "Подсказки выключены",
                Subtitle = "stratege.ru",
                Kind = "collect"
            }
        };
    }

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
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(selected ? 1.03 : 1, selected ? 1.03 : 1),
            Child = child
        };
        if (!double.IsNaN(width))
            border.Width = width;
        if (selected)
        {
            border.Effect = new DropShadowEffect
            {
                Color = Colors.White,
                BlurRadius = 18,
                ShadowDepth = 0,
                Opacity = 0.45
            };
        }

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
        if (!_nav.Library)
        {
            if (_keyboard)
                return _nav.Expanded
                    ? "Enter или Esc — свернуть    Q / E — фильтр    PgUp / PgDn — прокрутка"
                    : "Enter — открыть    Esc — закрыть    Q / E — фильтр    PgUp / PgDn — прокрутка";
            return _nav.Expanded
                ? "A или B — свернуть    L1 / R1 — фильтр    LT / RT — прокрутка"
                : "A — открыть    B — закрыть    L1 / R1 — фильтр    LT / RT — прокрутка";
        }

        if (_keyboard)
            return "Enter — открыть    Esc — назад    Q / E — вкладки    стрелки — выбор";
        return "A — открыть    B — назад    LB / RB — вкладки    стик — выбор";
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
