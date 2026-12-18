using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;

namespace AchievementOverlay;

/// <summary>
/// Per-game Useful URLs. The key is <c>appid|source</c>, the same key <see cref="LinkTemplates.Resolve"/> reads.
/// </summary>
public static class UsefulLinkEditor
{
    public static void Fill(
        Expander expander,
        System.Windows.Controls.Panel panel,
        string appId,
        IReadOnlyDictionary<string, string>? urls,
        Action<string, string, string>? save)
    {
        panel.Children.Clear();
        expander.Header = UiText.T("Useful links");
        expander.Visibility = save == null ? Visibility.Collapsed : Visibility.Visible;
        if (save == null)
            return;

        foreach (var source in LinkTemplates.EditableSources)
        {
            var key = LinkTemplates.OverrideKey(appId, source);
            var box = new TextBox
            {
                Text = urls != null && urls.TryGetValue(key, out var url) ? url : "",
                Height = 28,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var button = new Button { Content = UiText.T("Save"), Padding = new Thickness(10, 4, 10, 4), MinWidth = 90 };
            var captured = source;
            button.Click += (_, _) => save(appId, captured, box.Text);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = true };
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = Label(source),
                FontSize = 12,
                Opacity = 0.75,
                Margin = new Thickness(0, 0, 0, 4)
            });
            stack.Children.Add(box);
            row.Children.Add(stack);
            panel.Children.Add(row);
        }
    }

    private static string Label(string source) => source switch
    {
        LinkTemplates.MapGenie => "MapGenie",
        LinkTemplates.MapMaster => "MapMaster",
        LinkTemplates.PowerPyx => "PowerPyx",
        LinkTemplates.StopGame => "StopGame",
        LinkTemplates.Playground => "Playground",
        _ => source
    };
}
