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
    private readonly IReadOnlyList<GameAchievementList> _games;
    private bool _refreshing;
    private bool _closing;

    public AllGamesWindow(IReadOnlyList<GameAchievementList> games, string shortcut)
    {
        _games = games;
        InitializeComponent();
        DialogChrome.ApplyThemeBrushes(Resources);
        DialogChrome.ClampToScreen(this);
        DialogChrome.LoadWindowIcon(this);

        HintText.Text = string.IsNullOrWhiteSpace(shortcut)
            ? "Press Esc to close. The tray menu opens this window too."
            : $"Press {shortcut} or Esc to close. The tray menu opens this window too.";

        FilterBox.SelectedIndex = 0;
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => Refresh();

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
            DetailTitle.Text = "";
            DetailSummary.Text = "";
            Rows.ItemsSource = null;
            EmptyText.Visibility = Visibility.Visible;
            EmptyText.Text = _games.Count == 0
                ? "No games with achievement data were found."
                : noMatch ? "No games match." : "Select a game.";
            return;
        }

        var visibility = SelectedVisibility();
        var rows = AchievementCatalog.Filter(game.Achievements, visibility);
        DetailTitle.Text = game.GameName;
        DetailSummary.Text = visibility == AchievementVisibility.All
            ? game.Summary
            : $"{rows.Count} shown · {game.Summary}";
        Rows.ItemsSource = rows.Select(AchievementRowView.From).ToList();
        EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = rows.Count == 0 ? "No achievements in this filter." : "";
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
