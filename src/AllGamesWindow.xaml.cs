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
    private string? _tipsGameName;
    private List<AchievementRowView> _views = new();
    private CancellationTokenSource? _tips;

    public AllGamesWindow(IReadOnlyList<GameAchievementList> games, string shortcut)
    {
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
            _tipsGameName = null;
            _tips?.Cancel();
            if (GuidesButton != null)
                GuidesButton.Visibility = Visibility.Collapsed;
            if (RefreshTipsButton != null)
                RefreshTipsButton.Visibility = Visibility.Collapsed;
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
        _tipsGameName = game.GameName;
        GuidesButton.Visibility = Visibility.Visible;
        RefreshTipsButton.Visibility = Visibility.Visible;
        var visibility = SelectedVisibility();
        var rows = AchievementCatalog.Filter(game.Achievements, visibility);
        DetailTitle.Text = game.GameName;
        DetailSummary.Text = visibility == AchievementVisibility.All
            ? game.Summary
            : $"Показано {rows.Count} · {game.Summary}";
        _views = rows.Select(row => AchievementRowView.From(row, game.GameName, game.AppId)).ToList();
        Rows.ItemsSource = _views;
        RequestTips(force: false);
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = rows.Count == 0 ? "В этом фильтре нет достижений." : "";
    }

    private void OnRefreshTipsClick(object sender, RoutedEventArgs e) => RequestTips(force: true);

    private void RequestTips(bool force)
    {
        if (string.IsNullOrEmpty(_guidesAppId) || _views.Count == 0)
            return;

        _tips?.Cancel();
        _tips = new CancellationTokenSource();
        var token = _tips.Token;
        var service = StrategeTipService.Current;
        if (service == null || !service.Enabled)
            return;

        var appId = _guidesAppId;
        var gameName = _tipsGameName ?? appId;
        var views = _views;
        foreach (var view in views)
            view.ShowTipsLoading();

        service.BeginLoad(
            appId,
            gameName,
            views.Select(view => (view.ApiName, view.EnglishName)).ToList(),
            force,
            (apiName, tips) => Dispatcher.BeginInvoke(() =>
            {
                if (token.IsCancellationRequested)
                    return;
                views.FirstOrDefault(view => view.ApiName == apiName)?.ApplyTips(tips);
            }),
            token);
    }

    private void OnGuidesClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_guidesAppId))
            AchievementLinks.Open(AchievementLinks.SteamGuides(_guidesAppId));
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
}
