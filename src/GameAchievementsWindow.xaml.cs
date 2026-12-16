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
    private List<AchievementRowView> _views = new();
    private CancellationTokenSource? _tips;

    public GameAchievementsWindow(GameAchievementList? game, RunningGameHow how, string shortcut)
    {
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
        }
        else
        {
            _game = game;
            Title = $"Достижения — {game.GameName}";
            TitleText.Text = game.GameName;
            SummaryText.Text = game.Summary;
            GuidesButton.Visibility = Visibility.Visible;
            RefreshTipsButton.Visibility = Visibility.Visible;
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
            .Select(row => AchievementRowView.From(row, game.GameName, game.AppId))
            .ToList();
        _views = views;
        Rows.ItemsSource = views;
        RequestTips(force: false);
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

    private void OnRefreshTipsClick(object sender, RoutedEventArgs e) => RequestTips(force: true);

    private void RequestTips(bool force)
    {
        if (_game == null || _views.Count == 0)
            return;

        _tips?.Cancel();
        _tips = new CancellationTokenSource();
        var token = _tips.Token;
        var service = StrategeTipService.Current;
        if (service == null || !service.Enabled)
            return;

        foreach (var view in _views)
            view.ShowTipsLoading();

        service.BeginLoad(
            _game.AppId,
            _game.GameName,
            _views.Select(view => (view.ApiName, view.EnglishName)).ToList(),
            force,
            (apiName, tips) => Dispatcher.BeginInvoke(() =>
            {
                if (token.IsCancellationRequested)
                    return;
                _views.FirstOrDefault(view => view.ApiName == apiName)?.ApplyTips(tips);
            }),
            token);
    }

    private void OnGuidesClick(object sender, RoutedEventArgs e)
    {
        if (_game != null)
            AchievementLinks.Open(AchievementLinks.SteamGuides(_game.AppId));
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
        _esc?.Dispose();
        _esc = null;
        base.OnClosed(e);
    }
}
