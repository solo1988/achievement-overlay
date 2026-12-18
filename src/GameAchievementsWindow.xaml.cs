using System.Windows;
using System.Windows.Input;

namespace AchievementOverlay;

/// <summary>
/// The full achievement list for one game, drawn over the display the game is on. Esc is registered
/// globally for the same reason the recent panel does it: a game that keeps keyboard focus would
/// otherwise swallow the key. Id 9998, beside the recent panel's 9999 — if that panel is already
/// holding Esc, this registration fails and the window's own key handler is the fallback.
/// </summary>
public partial class GameAchievementsWindow : Window
{
    private const int EscHotkeyId = 9998;

    private GlobalHotkey? _esc;
    private bool _closing;
    private GameAchievementList? _game;
    private readonly TipSession _tips = new();
    private readonly Func<string, string>? _readStrategeUrl;
    private readonly Action<string, string>? _writeStrategeUrl;
    private readonly string? _screenshotRoot;
    private readonly IEnumerable<string>? _linkTemplates;
    private readonly IReadOnlyDictionary<string, string>? _linkOverrides;
    private readonly Dictionary<string, string> _usefulUrls;
    private readonly Action<string, string, string>? _writeUsefulUrl;

    public GameAchievementsWindow(
        GameAchievementList? game,
        RunningGameHow how,
        string shortcut,
        Func<string, string>? readStrategeUrl = null,
        Action<string, string>? writeStrategeUrl = null,
        string? screenshotRoot = null,
        IEnumerable<string>? linkTemplates = null,
        IReadOnlyDictionary<string, string>? linkOverrides = null,
        Action<string, string, string>? writeUsefulUrl = null)
    {
        _readStrategeUrl = readStrategeUrl;
        _writeStrategeUrl = writeStrategeUrl;
        _screenshotRoot = screenshotRoot;
        _linkTemplates = linkTemplates;
        _linkOverrides = linkOverrides;
        _usefulUrls = new Dictionary<string, string>(linkOverrides ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        _writeUsefulUrl = writeUsefulUrl;
        InitializeComponent();
        DialogChrome.ApplyThemeBrushes(Resources);
        DialogChrome.ClampToScreen(this);
        DialogChrome.LoadWindowIcon(this);

        HintText.Text = string.IsNullOrWhiteSpace(shortcut)
            ? "Esc — закрыть"
            : $"{shortcut} или Esc — закрыть";
        SourceText.Text = Describe(how);

        if (game == null)
        {
            TitleText.Text = "Текущая игра";
            SummaryText.Visibility = Visibility.Collapsed;
            EmptyText.Text = "Нет данных о достижениях. Запустите игру или откройте «Все игры» из меню в трее.";
            ShowUsefulLinks(null);
        }
        else
        {
            _game = game;
            Title = $"Достижения — {game.GameName}";
            TitleText.Text = game.GameName;
            SummaryText.Text = game.Summary;
            GuidesButton.Visibility = Visibility.Visible;
            ShowStrategeUrl(game.AppId);
            ShowUsefulLinks(game.AppId);
            BindRows(game);
        }

        Loaded += (_, _) => RegisterEsc();
    }

    public void ApplyName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ApplyName(name));
            return;
        }

        Title = $"Достижения — {name.Trim()}";
        TitleText.Text = name.Trim();
        if (_game != null)
        {
            _game = _game.WithName(name);
            BindRows(_game);
        }
    }

    private void BindRows(GameAchievementList game)
    {
        var views = game.Achievements
            .Select(row => AchievementRowView.From(row, game.GameName, game.AppId, _screenshotRoot, _linkTemplates, _linkOverrides))
            .ToList();
        Rows.ItemsSource = views;
        _tips.Show(StrategeTipService.Current, game.AppId, views, ApplyTipsHeader, Dispatcher);
        if (views.Count == 0)
            EmptyText.Text = "В схеме и в файле открытий нет достижений.";
        else
            EmptyText.Visibility = Visibility.Collapsed;
    }

    /// <summary>Centres the window on the work area the foreground window is on.</summary>
    public void PlaceOver(Rect area)
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Math.Max(area.Left, area.Left + (area.Width - Width) / 2);
        Top = Math.Max(area.Top, area.Top + (area.Height - Height) / 2);
    }

    private static string Describe(RunningGameHow how) => how switch
    {
        RunningGameHow.Foreground => "Игра на переднем плане.",
        RunningGameHow.RunningProcess => "Запущенная игра. Окно на переднем плане — не она.",
        RunningGameHow.LastActive => "Запущенная игра не найдена. Показана та, что последней обновила достижение в этом сеансе.",
        RunningGameHow.NewestFile => "Запущенная игра не найдена. Показан файл открытий, записанный последним.",
        _ => "Запущенная игра не найдена."
    };

    private void RegisterEsc()
    {
        try
        {
            _esc = new GlobalHotkey(EscHotkeyId, "Escape", () => Dispatcher.BeginInvoke(new Action(RequestClose)));
            if (_esc.IsRegistered)
                return;

            _esc.Dispose();
            _esc = null;
            Logger.Info("Could not register Esc to close the current-game list");
        }
        catch (Exception ex)
        {
            Logger.Info($"Could not register Esc to close the current-game list: {ex.Message}");
            _esc = null;
        }
    }

    private void ApplyTipsHeader(TipHeaderState state) => TipHeaderBinder.Apply(TipsButton, TipsLabel, state, Resources);

    private void ShowStrategeUrl(string appId)
    {
        if (_writeStrategeUrl == null)
            return;

        StrategeUrlRow.Visibility = Visibility.Visible;
        StrategeUrlBox.Text = _readStrategeUrl?.Invoke(appId) ?? "";
    }

    private void OnSaveStrategeUrl(object sender, RoutedEventArgs e)
    {
        if (_game == null || _writeStrategeUrl == null)
            return;

        _writeStrategeUrl(_game.AppId, StrategeUrlBox.Text.Trim());
    }

    private void ShowUsefulLinks(string? appId)
    {
        if (UsefulLinksExpander == null || UsefulLinksPanel == null)
            return;
        if (appId == null)
        {
            UsefulLinksExpander.Visibility = Visibility.Collapsed;
            return;
        }

        UsefulLinkEditor.Fill(UsefulLinksExpander, UsefulLinksPanel, appId, _usefulUrls, _writeUsefulUrl == null ? null : SaveUseful);
    }

    private void SaveUseful(string appId, string source, string url)
    {
        _writeUsefulUrl?.Invoke(appId, source, url);
        var key = LinkTemplates.OverrideKey(appId, source);
        var normalized = LinkTemplates.NormalizeUrl(url);
        if (normalized.Length == 0)
            _usefulUrls.Remove(key);
        else
            _usefulUrls[key] = normalized;
    }

    private void OnCollectTipsClick(object sender, RoutedEventArgs e)
    {
        if (_game == null)
            return;

        StrategeTipService.Current?.BeginCollect(_game.AppId, _game.GameName, TipSession.Names(_game));
    }

    private void OnGuidesClick(object sender, RoutedEventArgs e)
    {
        if (_game != null)
            AchievementLinks.Open(AchievementLinks.SteamGuides(_game.AppId, _linkTemplates, _linkOverrides));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => RequestClose();

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            RequestClose();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    private void RequestClose()
    {
        if (_closing)
            return;

        _closing = true;
        try
        {
            Close();
        }
        catch (InvalidOperationException)
        {
            // Already closing.
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _tips.Dispose();
        _esc?.Dispose();
        _esc = null;
        base.OnClosed(e);
    }
}
