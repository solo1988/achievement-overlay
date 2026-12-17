using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;

namespace AchievementOverlay;

/// <summary>
/// A button that opens its URL in the default browser. The list template lives in a resource
/// dictionary, which has no click handler of its own, so the URL rides on the button.
/// </summary>
public static class ExternalLink
{
    public static readonly DependencyProperty UrlProperty = DependencyProperty.RegisterAttached(
        "Url", typeof(string), typeof(ExternalLink), new PropertyMetadata(null, OnUrlChanged));

    public static void SetUrl(DependencyObject element, string? value) => element.SetValue(UrlProperty, value);

    public static string? GetUrl(DependencyObject element) => (string?)element.GetValue(UrlProperty);

    private static void OnUrlChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not Button button)
            return;

        button.Click -= OnClick;
        if (!string.IsNullOrWhiteSpace(e.NewValue as string))
            button.Click += OnClick;
    }

    private static void OnClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
            return;

        var url = GetUrl(button);
        if (!string.IsNullOrEmpty(url) && File.Exists(url))
            ImageViewer.Show(url);
        else
            AchievementLinks.Open(url);
    }
}

/// <summary>A black window with one picture. Esc, Backspace, or a click closes it.</summary>
public static class ImageViewer
{
    public static void Show(string path)
    {
        var image = TipLineView.LoadFrozen(path, 1920);
        if (image == null)
            return;

        var window = new Window
        {
            WindowStyle = WindowStyle.None,
            WindowState = WindowState.Maximized,
            Background = Brushes.Black,
            Topmost = true,
            ShowInTaskbar = false,
            Content = new Image
            {
                Source = image,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(24)
            }
        };
        window.MouseLeftButtonUp += (_, _) => window.Close();
        window.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Back)
                window.Close();
        };
        window.Show();
    }
}
