using System.IO;
using System.Runtime.ExceptionServices;
using System.Windows;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class PowerMenuTests
{
    [Fact]
    public void XShutsDown_YSleeps_BLeavesTheLibraryWithoutTouchingPower()
    {
        Assert.Equal(PowerAction.Shutdown, PowerMenu.ActionFor(PanelCommand.PlayGame));
        Assert.Equal(PowerAction.Sleep, PowerMenu.ActionFor(PanelCommand.NextLink));
        Assert.True(PowerMenu.IsCancel(PanelCommand.Back));
        Assert.Null(PowerMenu.ActionFor(PanelCommand.Back));
        Assert.Null(PowerMenu.ActionFor(PanelCommand.Confirm));
        Assert.Null(PowerMenu.ActionFor(PanelCommand.Right));
        Assert.Equal("/s /t 0", PowerControl.ShutdownArguments);
        var start = PowerControl.ShutdownStartInfo();
        Assert.EndsWith("shutdown.exe", start.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("/s /t 0", start.Arguments);
    }

    [Fact]
    public void PowerDialog_OpensFromTheLibrary_AndBReturnsToIt()
    {
        Sta(() =>
        {
            var calls = new List<PowerAction>();
            var window = new OverlayPanelWindow([Game()], null, "", false, powerExecutor: action =>
            {
                calls.Add(action);
                return true;
            });
            try
            {
                var libraryAction = Assert.IsType<System.Windows.Controls.Button>(
                    Assert.Single(window.LibraryHeaderActions.Children));
                Assert.True(libraryAction.IsEnabled);
                Assert.Equal("\uE713", Assert.IsType<System.Windows.Controls.TextBlock>(libraryAction.Content).Text);
                Assert.Equal(Visibility.Collapsed, window.PowerDialog.Visibility);

                // The button is the mouse path. The command is the controller path.
                libraryAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.True(window.PowerDialogOpen);
                Assert.Equal(Visibility.Visible, window.PowerDialog.Visibility);
                Assert.Equal(3, window.PowerOptions.Children.Count);
                var options = window.PowerOptions.Children.OfType<System.Windows.Controls.Button>().ToList();
                Assert.Contains("Выключение компьютера", OptionText(options[0]));
                Assert.Contains("X", OptionText(options[0]));
                Assert.Contains("Спящий режим", OptionText(options[1]));
                Assert.Contains("Y", OptionText(options[1]));
                Assert.Contains("Отмена", OptionText(options[2]));
                Assert.Contains("B", OptionText(options[2]));
                Assert.Empty(calls);

                // Back closes only the dialog. The library and its cursor stay as they were.
                window.Apply(PanelCommand.Back);
                Assert.False(window.PowerDialogOpen);
                Assert.Equal(Visibility.Collapsed, window.PowerDialog.Visibility);
                Assert.True(window.Library);
                Assert.Empty(calls);
                Assert.Single(window.LibraryHeaderActions.Children);
                Assert.Equal(
                    "\uE713",
                    Assert.IsType<System.Windows.Controls.TextBlock>(
                        window.LibraryHeaderActions.Children.OfType<System.Windows.Controls.Button>().Single().Content).Text);
                Assert.Equal(3, window.LibraryActions.Children.Count);
                Assert.Equal(Visibility.Visible, window.LibraryPane.Visibility);
                Assert.Single(window.LibraryTiles.Children);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void PowerDialog_ConsumesXForyAndB_AndDoesNotLeakThemToTheLibrary()
    {
        Sta(() =>
        {
            var calls = new List<PowerAction>();
            var window = new OverlayPanelWindow([Game()], null, "", false, powerExecutor: action =>
            {
                calls.Add(action);
                return true;
            });
            try
            {
                window.Apply(PanelCommand.PlayGame);
                window.Apply(PanelCommand.PlayGame);
                Assert.Equal([PowerAction.Shutdown], calls);
                Assert.False(window.PowerDialogOpen);

                window.Apply(PanelCommand.Right);
                window.Apply(PanelCommand.PlayGame);
                window.Apply(PanelCommand.NextLink);
                Assert.Equal([PowerAction.Shutdown, PowerAction.Sleep], calls);
                Assert.False(window.PowerDialogOpen);
                Assert.True(window.Library);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void PowerDialog_KeepsTheMenuOpenAndTellsTheUser_WhenWindowsRefusesTheAction()
    {
        Sta(() =>
        {
            var window = new OverlayPanelWindow([Game()], null, "", false, powerExecutor: _ => false);
            try
            {
                window.Apply(PanelCommand.PlayGame);
                window.Apply(PanelCommand.PlayGame);
                Assert.True(window.PowerDialogOpen);
                Assert.Equal(Visibility.Visible, window.PowerStatus.Visibility);
                Assert.Contains("Не удалось", window.PowerStatus.Text);

                window.Apply(PanelCommand.NextLink);
                Assert.True(window.PowerDialogOpen);
                Assert.Contains("спящий", window.PowerStatus.Text);

                window.Apply(PanelCommand.Back);
                Assert.False(window.PowerDialogOpen);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public void XOnAGamePage_StillLaunchesTheGame_AndDoesNotOpenThePowerDialog()
    {
        Sta(() =>
        {
            var game = Game();
            var window = new OverlayPanelWindow([game], game, "", false, powerExecutor: _ =>
            {
                throw new InvalidOperationException("The game page must not use the power dialog.");
            });
            try
            {
                window.Apply(PanelCommand.Confirm);
                Assert.False(window.Library);
                Assert.True(window.PowerDialogOpen == false);
                window.Apply(PanelCommand.PlayGame);
                Assert.False(window.PowerDialogOpen);
                Assert.Equal(Visibility.Collapsed, window.PowerDialog.Visibility);
                Assert.True(window.LibraryActions.Children.Count == 0);
                Assert.Empty(window.LibraryHeaderActions.Children);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static GameAchievementList Game() => new()
    {
        AppId = "1",
        GameName = "Test Game",
        Achievements =
        [
            new AchievementRow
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
        ]
    };

    private static string OptionText(System.Windows.Controls.Button button)
    {
        if (button.Content is string plain)
            return plain;
        if (button.Content is not System.Windows.Controls.Grid grid)
            return "";
        return string.Join(" ", grid.Children.OfType<System.Windows.Controls.Border>()
            .Select(border => border.Child as System.Windows.Controls.TextBlock)
            .Where(block => block != null)
            .Select(block => block!.Text)
            .Concat(grid.Children.OfType<System.Windows.Controls.TextBlock>().Select(block => block.Text)));
    }

    private static void Sta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error != null)
            ExceptionDispatchInfo.Capture(error).Throw();
    }
}
