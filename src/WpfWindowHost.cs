using System.Windows;
using System.Windows.Forms.Integration;

namespace AchievementOverlay;

/// <summary>
/// The tray's message loop is WinForms. A WPF window opened with <see cref="Window.Show"/> from
/// that loop does not receive <c>WM_CHAR</c>, so a text box takes Space — the TextBox handles that
/// key itself — and drops every letter, Latin or Cyrillic. <see cref="Window.ShowDialog"/>, which
/// the settings window uses, runs a loop that already forwards those messages.
/// </summary>
internal static class WpfWindowHost
{
    public static void ShowModeless(Window window)
    {
        ElementHost.EnableModelessKeyboardInterop(window);
        window.Show();
        window.Activate();
    }
}
