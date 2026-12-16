using System.Windows;
using Button = System.Windows.Controls.Button;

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
        if (sender is Button button)
            AchievementLinks.Open(GetUrl(button));
    }
}
