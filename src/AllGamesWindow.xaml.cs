using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AchievementOverlay;

/// <summary>
/// Every game this app has achievement data for, and where each achievement stands. Esc closes it
/// only while the window is focused — unlike the current-game overlay, this one is not held over a
/// game, and a global Esc would dismiss it out from under a keypress meant for something else.
/// </summary>
public partial class AllGamesWindow : Window
{
    private List<GameAchievementList> _games;
    private bool _refreshing;
    private bool _closing;
    private string? _guidesAppId;
    private GameAchievementList? _shown;
    private List<AchievementRowView> _views = new();
    private readonly TipSession _tips = new();
    private readonly Func<string, string>? _readStrategeUrl;
    private readonly Action<string, string>? _writeStrategeUrl;
    private readonly string? _screenshotRoot;
    private readonly IEnumerable<string>? _linkTemplates;
    private readonly IReadOnlyDictionary<string, string>? _linkOverrides;
    private readonly Dictionary<string, string> _usefulUrls;
    private readonly Action<string, string, string>? _writeUsefulUrl;

    public AllGamesWindow(
        IReadOnlyList<GameAchievementList> games,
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
        _games = games.ToList();
        InitializeComponent();
        DialogChrome.ApplyThemeBrushes(Resources);
        DialogChrome.ClampToScreen(this);
        DialogChrome.LoadWindowIcon(this);

        HintText.Text = string.IsNullOrWhiteSpace(shortcut)
            ? "Esc — закрыть. Это окно также открывается из меню в трее."
            : $"{shortcut} или Esc — закрыть. Это окно также открывается из меню в трее.";

        FilterBox.SelectedIndex = 0;
        Loaded += (_, _) => SearchBox.Focus();
    }

    /// <summary>Replaces the list after Steam titles arrive. Safe to call from a background task.</summary>
    public void ReplaceGames(IReadOnlyList<GameAchievementList> games)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ReplaceGames(games));
            return;
        }

        if (_closing)
            return;

        _games = games.ToList();
        Refresh();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (SearchHint != null)
            SearchHint.Visibility = string.IsNullOrEmpty(SearchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        Refresh();
    }

    private void OnFilterChanged(object sender, SelectionChangedEventArgs e) => Refresh();

    private void OnGameSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing)
            return;

        ShowGame(GamesList.SelectedItem as GameAchievementList, noMatch: false);
    }

    private void Refresh()
    {
        if (_refreshing || GamesList == null || SearchBox == null || FilterBox == null)
            return;

        _refreshing = true;
        try
        {
            var previous = (GamesList.SelectedItem as GameAchievementList)?.AppId;
            var visibility = SelectedVisibility();
            var shown = _games
                .Where(game => AchievementCatalog.MatchesQuery(game.GameName, game.AppId, SearchBox.Text))
                .Where(game => visibility == AchievementVisibility.All
                    || AchievementCatalog.Filter(game.Achievements, visibility).Count > 0)
                .ToList();

            GamesList.ItemsSource = shown;
            var keep = shown.FirstOrDefault(game => game.AppId == previous) ?? shown.FirstOrDefault();
            GamesList.SelectedItem = keep;
            ShowGame(keep, noMatch: keep == null && _games.Count > 0);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private AchievementVisibility SelectedVisibility() => FilterBox.SelectedIndex switch
    {
        1 => AchievementVisibility.Obtained,
        2 => AchievementVisibility.NotObtained,
        _ => AchievementVisibility.All
    };

    private void ShowGame(GameAchievementList? game, bool noMatch)
    {
        if (game == null)
        {
            _guidesAppId = null;
            _shown = null;
            _tips.Close();
            if (GuidesButton != null)
                GuidesButton.Visibility = Visibility.Collapsed;
            if (TipsButton != null && TipsLabel != null)
                TipHeaderBinder.Apply(TipsButton, TipsLabel, TipHeaderState.Hidden, Resources);
            if (StrategeUrlRow != null)
                StrategeUrlRow.Visibility = Visibility.Collapsed;
            ShowUsefulLinks(null);
            DetailTitle.Text = "";
            DetailSummary.Text = "";
            Rows.ItemsSource = null;
            EmptyText.Visibility = Visibility.Visible;
            EmptyText.Text = _games.Count == 0
                ? "Игр с достижениями не найдено."
                : noMatch ? "Ничего не найдено." : "Выберите игру.";
            return;
        }

        _guidesAppId = game.AppId;
        _shown = game;
        if (_writeStrategeUrl != null)
        {
            StrategeUrlRow.Visibility = Visibility.Visible;
            StrategeUrlBox.Text = _readStrategeUrl?.Invoke(game.AppId) ?? "";
        }
        ShowUsefulLinks(game.AppId);
        GuidesButton.Visibility = Visibility.Visible;
        var visibility = SelectedVisibility();
        var rows = AchievementCatalog.Filter(game.Achievements, visibility);
        DetailTitle.Text = game.GameName;
        DetailSummary.Text = visibility == AchievementVisibility.All
            ? game.Summary
            : $"Показано {rows.Count} · {game.Summary}";
        _views = rows.Select(row => AchievementRowView.From(row, game.GameName, game.AppId, _screenshotRoot, _linkTemplates, _linkOverrides)).ToList();
        Rows.ItemsSource = _views;
        _tips.Show(StrategeTipService.Current, game.AppId, _views, ApplyTipsHeader, Dispatcher);
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = rows.Count == 0 ? "В этом фильтре нет достижений." : "";
    }

    private void ApplyTipsHeader(TipHeaderState state) => TipHeaderBinder.Apply(TipsButton, TipsLabel, state, Resources);

    private void OnSaveStrategeUrl(object sender, RoutedEventArgs e)
    {
        if (_shown == null || _writeStrategeUrl == null)
            return;

        _writeStrategeUrl(_shown.AppId, StrategeUrlBox.Text.Trim());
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
        if (_shown == null)
            return;

        StrategeTipService.Current?.BeginCollect(_shown.AppId, _shown.GameName, TipSession.Names(_shown));
    }

    private void OnGuidesClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_guidesAppId))
            AchievementLinks.Open(AchievementLinks.SteamGuides(_guidesAppId, _linkTemplates, _linkOverrides));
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

    protected override void OnClosed(EventArgs e)
    {
        _tips.Dispose();
        base.OnClosed(e);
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
}
