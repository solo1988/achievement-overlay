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

    public GameAchievementsWindow(GameAchievementList? game, RunningGameHow how, string shortcut)
    {
        InitializeComponent();
        DialogChrome.ApplyThemeBrushes(Resources);
        DialogChrome.ClampToScreen(this);
        DialogChrome.LoadWindowIcon(this);

        HintText.Text = string.IsNullOrWhiteSpace(shortcut)
            ? "Press Esc to close"
            : $"Press {shortcut} or Esc to close";
        SourceText.Text = Describe(how);

        if (game == null)
        {
            TitleText.Text = "Current game";
            SummaryText.Visibility = Visibility.Collapsed;
            EmptyText.Text = "No achievement data was found. Run a tracked game, or open All games from the tray.";
        }
        else
        {
            Title = $"Achievement Overlay — {game.GameName}";
            TitleText.Text = game.GameName;
            SummaryText.Text = game.Summary;
            var views = game.Achievements.Select(AchievementRowView.From).ToList();
            Rows.ItemsSource = views;
            if (views.Count == 0)
                EmptyText.Text = "No achievements in the schema or the unlock file.";
            else
                EmptyText.Visibility = Visibility.Collapsed;
        }

        Loaded += (_, _) => RegisterEsc();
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
        RunningGameHow.Foreground => "The game in front.",
        RunningGameHow.RunningProcess => "A tracked game that is running. The window in front is not one of them.",
        RunningGameHow.LastActive => "No running game matched. Showing the one that last updated an achievement this session.",
        RunningGameHow.NewestFile => "No running game matched. Showing the unlock file written most recently.",
        _ => "No running game matched."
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
