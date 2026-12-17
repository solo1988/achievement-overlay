using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AchievementOverlay;

public sealed class OverlayCard
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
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
            image.UriSource = new Uri(pngPath!);
            image.EndInit();
            image.Freeze();
            Backdrop.Source = image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException)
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
            Key.Left => PanelCommand.Left,
            Key.Right => PanelCommand.Right,
            Key.Up => PanelCommand.Up,
            Key.Down => PanelCommand.Down,
            Key.Enter => PanelCommand.Confirm,
            Key.Escape => PanelCommand.Back,
            Key.Q => PanelCommand.PreviousTab,
            Key.E => PanelCommand.NextTab,
            Key.PageDown => PanelCommand.ScrollDown,
            Key.PageUp => PanelCommand.ScrollUp,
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
            case "collect" when _game != null && StrategeTipService.Current != null:
                StrategeTipService.Current.BeginCollect(_game.AppId, _game.GameName, TipSession.Names(_game));
                break;
            case "achievement":
                _nav = _nav with { Tab = PanelTab.Tips, Index = 0, Scroll = 0 };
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
            _nav = _nav with { Index = 0 };
        else if (_nav.Index >= _cards.Count)
            _nav = _nav with { Index = _cards.Count - 1 };

        var game = CurrentGame();
        if (_nav.Library)
        {
            TitleText.Text = "Библиотека";
            SubtitleText.Text = "Выберите игру";
            ProgressText.Text = $"{_games.Count}";
            Progress.Value = 0;
            Panel.VerticalAlignment = VerticalAlignment.Center;
            Panel.Height = 640;
        }
        else if (game != null)
        {
            TitleText.Text = game.GameName;
            SubtitleText.Text = game.Summary;
            ProgressText.Text = game.Summary;
            Progress.Value = game.TotalCount == 0 ? 0 : (double)game.EarnedCount / game.TotalCount;
            Panel.VerticalAlignment = VerticalAlignment.Bottom;
            Panel.Height = 520;
        }

        Tabs.Children.Clear();
        if (!_nav.Library)
        {
            foreach (PanelTab tab in Enum.GetValues<PanelTab>())
            {
                var selected = tab == _nav.Tab;
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 0, 8, 0),
                    Background = selected ? BrushOf("#2E6BFF") : BrushOf("#22FFFFFF"),
                    Child = new TextBlock
                    {
                        Text = PanelNavigator.TabTitle(tab),
                        FontSize = 14,
                        Foreground = Brushes.White
                    }
                };
                Tabs.Children.Add(chip);
            }
        }

        Cards.Children.Clear();
        for (var i = 0; i < _cards.Count; i++)
            Cards.Children.Add(CardVisual(_cards[i], i == _nav.Index));

        Detail.Children.Clear();
        foreach (var block in DetailBlocks())
            Detail.Children.Add(block);

        DetailScroll.ScrollToVerticalOffset(_nav.Scroll * 36);
        CardScroll.ScrollToVerticalOffset(Math.Max(0, _nav.Index - 2) * 64);
        Hints.Text = HintText();
    }

    private List<OverlayCard> BuildCards()
    {
        if (_nav.Library)
        {
            return _games.Select(game => new OverlayCard
            {
                Title = game.GameName,
                Subtitle = game.Summary,
                Kind = "game",
                Game = game
            }).ToList();
        }

        var game = CurrentGame();
        if (game == null)
            return new List<OverlayCard>();

        switch (_nav.Tab)
        {
            case PanelTab.Tips:
                var tips = new List<OverlayCard>
                {
                    new()
                    {
                        Title = _tipsEnabled ? "Собрать подсказки" : "Подсказки выключены",
                        Subtitle = "stratege.ru",
                        Kind = "collect"
                    }
                };
                var selected = SelectedAchievement(game);
                if (selected != null)
                    tips.Add(new OverlayCard { Title = selected.DisplayName, Subtitle = "Текст подсказок справа", Kind = "achievement", Achievement = selected });
                return tips;
            case PanelTab.Screenshots:
                var folder = Path.Combine(_screenshotRoot, game.AppId);
                var shots = new List<OverlayCard>
                {
                    new() { Title = "Открыть папку", Subtitle = folder, Kind = "folder", Payload = folder }
                };
                if (Directory.Exists(folder))
                {
                    foreach (var file in Directory.GetFiles(folder, "*.png").OrderByDescending(File.GetLastWriteTimeUtc).Take(24))
                        shots.Add(new OverlayCard { Title = Path.GetFileName(file), Subtitle = "", Kind = "shot", Payload = file });
                }
                return shots;
            default:
                var rows = Highlight(game);
                var cards = rows.Select(row => new OverlayCard
                {
                    Title = string.IsNullOrEmpty(row.DisplayName) ? row.ApiName : row.DisplayName,
                    Subtitle = row.Earned ? "Получено" : "Не получено",
                    Kind = "achievement",
                    Achievement = row
                }).ToList();
                var focus = SelectedAchievement(game);
                var english = focus == null ? "" : (string.IsNullOrWhiteSpace(focus.EnglishName) ? focus.ApiName : focus.EnglishName);
                cards.Add(new OverlayCard
                {
                    Title = "YouTube",
                    Subtitle = english,
                    Kind = "youtube",
                    Payload = focus == null ? null : AchievementLinks.YouTube(game.GameName, english)
                });
                cards.Add(new OverlayCard
                {
                    Title = "Руководства Steam",
                    Subtitle = game.AppId,
                    Kind = "guides",
                    Payload = AchievementLinks.SteamGuides(game.AppId)
                });
                return cards;
        }
    }

    private IEnumerable<UIElement> DetailBlocks()
    {
        var game = CurrentGame();
        if (_nav.Library || game == null)
        {
            yield return Paragraph("Откройте игру, чтобы смотреть достижения и подсказки.", 16);
            yield break;
        }

        if (_nav.Tab == PanelTab.Screenshots)
        {
            yield return Paragraph("Скриншоты полного получения лежат в папке игры.", 16);
            yield break;
        }

        var row = SelectedAchievement(game);
        if (row == null)
        {
            yield return Paragraph("Нет достижений.", 16);
            yield break;
        }

        yield return Paragraph(string.IsNullOrEmpty(row.DisplayName) ? row.ApiName : row.DisplayName, 20, bold: true);
        if (!string.IsNullOrEmpty(row.Description))
            yield return Paragraph(row.Description, 14);
        yield return Paragraph(row.Earned ? "Получено" : "Не получено", 13);

        if (_nav.Tab != PanelTab.Tips)
            yield break;

        var cached = StrategeTipService.Current?.Cache.Load(game.AppId);
        if (cached == null || !cached.Achievements.TryGetValue(row.ApiName, out var tips) || tips.Tips.Count == 0)
        {
            yield return Paragraph(_tipsEnabled
                ? "Подсказок в кэше нет. «Собрать подсказки» запрашивает stratege.ru."
                : "Загрузка подсказок выключена в настройках.", 14);
            yield break;
        }

        foreach (var tip in Flatten(tips.Tips))
        {
            var who = string.IsNullOrEmpty(tip.Author) ? "Автор неизвестен" : tip.Author;
            yield return Paragraph($"{who} — {tip.Date} · {tip.Hearts}", 13, bold: true);
            if (!string.IsNullOrEmpty(tip.Text))
                yield return Paragraph(tip.Text, 14);
        }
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

    private AchievementRow? SelectedAchievement(GameAchievementList game)
    {
        if (_nav.Tab == PanelTab.Achievements && _nav.Index >= 0 && _nav.Index < _cards.Count)
            return _cards[_nav.Index].Achievement;
        var rows = Highlight(game);
        return rows.Count == 0 ? game.Achievements.FirstOrDefault() : rows[0];
    }

    private static List<AchievementRow> Highlight(GameAchievementList game)
    {
        var earned = game.Achievements.Where(row => row.Earned).OrderByDescending(row => row.EarnedTime).Take(6);
        var locked = game.Achievements.Where(row => !row.Earned).Take(6);
        var rows = earned.Concat(locked).ToList();
        return rows.Count > 0 ? rows : game.Achievements.Take(12).ToList();
    }

    private GameAchievementList? CurrentGame()
    {
        if (_nav.Library)
            return null;
        return _game;
    }

    private UIElement CardVisual(OverlayCard card, bool selected)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 0, 0, 8),
            Background = selected ? BrushOf("#2A3A66") : BrushOf("#18FFFFFF"),
            BorderThickness = new Thickness(selected ? 2 : 1),
            BorderBrush = selected ? BrushOf("#7EB6FF") : BrushOf("#33FFFFFF"),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(selected ? 1.04 : 1, selected ? 1.04 : 1),
            Child = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = card.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = card.Subtitle, FontSize = 12, Opacity = 0.75, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }
                }
            }
        };
        return border;
    }

    private static TextBlock Paragraph(string text, double size, bool bold = false) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = Brushes.White,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 8)
    };

    private string HintText()
    {
        if (_keyboard)
            return "Enter — открыть    Esc — назад    Q / E — вкладки    стрелки — выбор    PgUp / PgDn — прокрутка";
        return "A — открыть    B — назад    LB / RB — вкладки    стик или крестовина — выбор    LT / RT — прокрутка";
    }

    private void PlayEntrance()
    {
        Scrim.Opacity = 0;
        Panel.Opacity = 0;
        Scrim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        Panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
        PanelShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(24, 0, TimeSpan.FromMilliseconds(220)));
    }

    private static SolidColorBrush BrushOf(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        brush.Freeze();
        return brush;
    }
}
