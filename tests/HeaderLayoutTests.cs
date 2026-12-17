using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using Xunit;
using Button = System.Windows.Controls.Button;

namespace AchievementOverlay.Tests;

/// <summary>
/// Widths are device-independent pixels, which is the unit WPF lays out in at 100%, 125% and 150%.
/// A narrow slot is the high-DPI case of a small window.
/// </summary>
public class HeaderLayoutTests
{
    private const string Title = "Clive Barker's Hellraiser: Revival";
    private const string Summary = "Получено 0 из 40";
    private const string Hint = "Собраны: 17.12.2026 15:54 · есть новые картинки — обновите";

    [Fact]
    public void ALongTipHint_LeavesTheGameTitleOnOneLine()
    {
        Sta(() =>
        {
            var game = Game();
            var all = new AllGamesWindow(new[] { game }, "");
            var current = new GameAchievementsWindow(game, RunningGameHow.Foreground, "Ctrl+Shift+J");
            var panel = new OverlayPanelWindow(new[] { game }, game, "", false);

            try
            {
                Prepare(all.DetailTitle, all.DetailSummary, all.TipsLabel, all.TipsButton, all.GuidesButton);
                Prepare(current.TitleText, current.SummaryText, current.TipsLabel, current.TipsButton, current.GuidesButton);
                panel.TitleText.Text = Title;
                panel.SubtitleText.Text = Summary;
                panel.PercentText.Text = "0%";
                panel.ProgressText.Text = Summary;

                foreach (var width in new[] { 900.0, 640.0, 520.0 })
                {
                    AssertHeader(all.DetailHeader, all.DetailTitle, all.DetailSummary, all.TipsLabel, width);
                    AssertHeader(current.GameHeader, current.TitleText, current.SummaryText, current.TipsLabel, width);
                }

                AssertTitle(panel.PanelHeader, panel.TitleText, panel.SubtitleText, 640);
                AssertTitle(panel.PanelHeader, panel.TitleText, panel.SubtitleText, 480);
            }
            finally
            {
                all.Close();
                current.Close();
                panel.Close();
            }
        });
    }

    private static void Prepare(TextBlock title, TextBlock summary, TextBlock hint, Button tips, Button guides)
    {
        title.Text = Title;
        summary.Text = Summary;
        hint.Text = Hint;
        hint.Visibility = Visibility.Visible;
        tips.Visibility = Visibility.Visible;
        tips.Content = "Обновить подсказки";
        guides.Visibility = Visibility.Visible;
    }

    private static void AssertHeader(Grid header, TextBlock title, TextBlock summary, TextBlock hint, double width)
    {
        Measure(header, width);
        AssertTitle(header, title, summary, width);

        Assert.True(hint.ActualHeight < 72, $"Hint grew to {hint.ActualHeight:0}.");
        Assert.True(hint.ActualWidth <= Math.Max(width, header.ActualWidth) + 8,
            $"Hint is {hint.ActualWidth:0} wide inside {width:0}.");
        var titleBottom = title.TranslatePoint(new System.Windows.Point(0, title.ActualHeight), header).Y;
        var hintTop = hint.TranslatePoint(new System.Windows.Point(0, 0), header).Y;
        Assert.True(hintTop >= titleBottom - 1, "The hint is still beside the title.");
        Assert.Equal(Title, title.ToolTip);
        Assert.Equal(Hint, hint.ToolTip);
    }

    private static void AssertTitle(FrameworkElement header, TextBlock title, TextBlock summary, double width)
    {
        Measure(header, width);
        var floor = width >= 640 ? 160 : 120;
        Assert.True(title.ActualWidth >= floor, $"Title is {title.ActualWidth:0} inside {width:0}.");
        Assert.True(title.ActualHeight < 56, $"Title wrapped into a column {title.ActualHeight:0} tall.");
        Assert.True(summary.ActualWidth >= 120, $"Summary is {summary.ActualWidth:0} inside {width:0}.");
        Assert.True(summary.ActualHeight < 40, $"Summary wrapped into a column {summary.ActualHeight:0} tall.");
        Assert.Equal(Title, title.ToolTip);
        Assert.Equal(Summary, summary.ToolTip);
    }

    private static void Measure(FrameworkElement element, double width)
    {
        element.Measure(new System.Windows.Size(width, 800));
        element.Arrange(new System.Windows.Rect(0, 0, width, Math.Max(1, element.DesiredSize.Height)));
        element.UpdateLayout();
    }

    private static GameAchievementList Game() => new()
    {
        AppId = "1",
        GameName = Title,
        Achievements = new List<AchievementRow>
        {
            new()
            {
                ApiName = "A",
                DisplayName = "One",
                Description = "",
                Earned = false,
                EarnedTime = 0,
                Progress = 0,
                MaxProgress = 0,
                HasProgress = false
            }
        }
    };

    private static void Sta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
