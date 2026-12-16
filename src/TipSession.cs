using System.Windows;
using System.Windows.Media;
using WpfButton = System.Windows.Controls.Button;
using WpfControl = System.Windows.Controls.Control;
using WpfText = System.Windows.Controls.TextBlock;

namespace AchievementOverlay;

/// <summary>
/// Binds one window to the tip cache and, when a collection is already running, to that collection.
/// Nothing here starts a fetch. Closing the window drops the listener only.
/// </summary>
public sealed class TipSession : IDisposable
{
    private TipSubscription? _subscription;
    private int _generation;

    public void Show(
        StrategeTipService? service,
        string appId,
        IReadOnlyList<AchievementRowView> views,
        Action<TipHeaderState> applyHeader,
        System.Windows.Threading.Dispatcher dispatcher)
    {
        var generation = ++_generation;
        _subscription?.Dispose();
        _subscription = null;

        if (service == null || !service.Enabled)
        {
            applyHeader(TipHeaderState.Hidden);
            return;
        }

        _subscription = service.Subscribe(appId, update => dispatcher.BeginInvoke(new Action(() =>
        {
            if (generation != _generation)
                return;

            if (update.ApiName != null && update.Tips != null)
                views.FirstOrDefault(view => view.ApiName == update.ApiName)?.ApplyTips(update.Tips);

            applyHeader(TipHeaderState.Describe(
                service.Enabled,
                service.Cache.Load(appId),
                DateTimeOffset.Now,
                update.Running,
                update.Done,
                update.Total));
        })));

        var cache = service.Cache.Load(appId);
        foreach (var view in views)
        {
            if (cache.Achievements.TryGetValue(view.ApiName, out var tips) && tips.FetchedUnix > 0)
                view.ApplyTips(tips);
        }

        if (service.TryGetProgress(appId, out var done, out var total))
            applyHeader(TipHeaderState.Describe(true, cache, DateTimeOffset.Now, true, done, total));
        else
            applyHeader(TipHeaderState.Describe(true, cache, DateTimeOffset.Now, false, 0, 0));
    }

    public void Close()
    {
        _generation++;
        _subscription?.Dispose();
        _subscription = null;
    }

    public void Dispose() => Close();

    public static List<(string ApiName, string EnglishName)> Names(GameAchievementList game)
        => game.Achievements
            .Select(row => (row.ApiName, string.IsNullOrWhiteSpace(row.EnglishName) ? row.ApiName : row.EnglishName))
            .ToList();
}

public static class TipHeaderBinder
{
    public static void Apply(WpfButton button, WpfText label, TipHeaderState state, ResourceDictionary resources)
    {
        if (!state.Visible)
        {
            button.Visibility = Visibility.Collapsed;
            label.Visibility = Visibility.Collapsed;
            return;
        }

        button.Visibility = Visibility.Visible;
        button.Content = state.ButtonText;
        button.IsEnabled = state.Enabled;
        label.Text = state.Label ?? "";
        label.Visibility = string.IsNullOrEmpty(state.Label) ? Visibility.Collapsed : Visibility.Visible;

        if (state.Highlighted && resources["Accent"] is Brush accent)
        {
            button.Background = accent;
            button.BorderBrush = accent;
            button.Foreground = Contrast(accent);
        }
        else
        {
            button.ClearValue(WpfControl.BackgroundProperty);
            button.ClearValue(WpfControl.BorderBrushProperty);
            button.ClearValue(WpfControl.ForegroundProperty);
        }
    }

    private static Brush Contrast(Brush brush)
    {
        if (brush is not SolidColorBrush solid)
            return Brushes.White;

        var color = solid.Color;
        var luminance = (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255.0;
        return luminance > 0.6 ? Brushes.Black : Brushes.White;
    }
}
