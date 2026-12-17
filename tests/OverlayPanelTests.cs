using System.IO;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class ComboDetectorTests
{
    [Fact]
    public void ViewAndMenu_FiresOnceAfterTheHold_AndOnlyAfterRelease()
    {
        var detector = new ComboDetector();
        var both = GamepadButtons.View | GamepadButtons.Menu;

        Assert.False(detector.Tick(both, 0, GamepadCombo.ViewMenu, 500));
        Assert.False(detector.Tick(both, 499, GamepadCombo.ViewMenu, 500));
        Assert.True(detector.Tick(both, 500, GamepadCombo.ViewMenu, 500));
        Assert.False(detector.Tick(both, 900, GamepadCombo.ViewMenu, 500));
        Assert.False(detector.Tick(GamepadButtons.None, 1000, GamepadCombo.ViewMenu, 500));
        Assert.False(detector.Tick(both, 1000, GamepadCombo.ViewMenu, 500));
        Assert.True(detector.Tick(both, 1500, GamepadCombo.ViewMenu, 500));
    }

    [Fact]
    public void ReleasingEarly_RestartsTheHold()
    {
        var detector = new ComboDetector();
        var both = GamepadButtons.View | GamepadButtons.Menu;

        Assert.False(detector.Tick(both, 0, GamepadCombo.ViewMenu, 500));
        Assert.False(detector.Tick(GamepadButtons.View, 400, GamepadCombo.ViewMenu, 500));
        Assert.False(detector.Tick(both, 400, GamepadCombo.ViewMenu, 500));
        Assert.False(detector.Tick(both, 899, GamepadCombo.ViewMenu, 500));
        Assert.True(detector.Tick(both, 900, GamepadCombo.ViewMenu, 500));
    }

    [Fact]
    public void LbRbView_RequiresAllThree()
    {
        var detector = new ComboDetector();
        var partial = GamepadButtons.LB | GamepadButtons.RB;
        var full = partial | GamepadButtons.View;

        Assert.False(detector.Tick(partial, 0, GamepadCombo.LbRbView, 500));
        Assert.False(detector.Tick(partial, 800, GamepadCombo.LbRbView, 500));
        Assert.False(detector.Tick(full, 800, GamepadCombo.LbRbView, 500));
        Assert.True(detector.Tick(full, 1300, GamepadCombo.LbRbView, 500));
    }

    [Fact]
    public void APress_IsAnEdge_AndTheStickRepeats()
    {
        var edges = ComboDetector.Edges(GamepadButtons.None, GamepadButtons.A);
        Assert.Equal(new[] { PanelCommand.Confirm }, edges);
        Assert.Empty(ComboDetector.Edges(GamepadButtons.A, GamepadButtons.A));

        var stick = new StickRepeater();
        Assert.Equal(PanelCommand.Right, stick.Tick(20000, 0, 0));
        Assert.Null(stick.Tick(20000, 0, 100));
        Assert.Equal(PanelCommand.Right, stick.Tick(20000, 0, 200));
        Assert.Null(StickRepeater.Direction(1000, 1000));
    }
}

public class PanelNavigatorTests
{
    [Fact]
    public void ArrowsMoveAList_AndTabsResetTheIndex()
    {
        var nav = new PanelNav(false, PanelTab.Achievements, 0, 0);

        nav = PanelNavigator.Apply(nav, PanelCommand.Down, 5, 1, false, 10).Nav;
        Assert.Equal(1, nav.Index);
        nav = PanelNavigator.Apply(nav, PanelCommand.Up, 5, 1, false, 10).Nav;
        Assert.Equal(0, nav.Index);

        var tabbed = PanelNavigator.Apply(nav with { Index = 3 }, PanelCommand.NextTab, 5, 1, false, 10);
        Assert.Equal(PanelTab.Tips, tabbed.Nav.Tab);
        Assert.Equal(0, tabbed.Nav.Index);
        Assert.Equal(PanelTab.Screenshots, PanelNavigator.Cycle(PanelTab.Tips, 1));
        Assert.Equal(PanelTab.Achievements, PanelNavigator.Cycle(PanelTab.Achievements, -1));
    }

    [Fact]
    public void GridMovesByColumns_AndBackClosesOnlyAtTheTop()
    {
        var nav = new PanelNav(true, PanelTab.Achievements, 0, 0);
        var right = PanelNavigator.Apply(nav, PanelCommand.Right, 8, 4, false, 0);
        Assert.Equal(1, right.Nav.Index);
        var down = PanelNavigator.Apply(right.Nav, PanelCommand.Down, 8, 4, false, 0);
        Assert.Equal(5, down.Nav.Index);

        var closed = PanelNavigator.Apply(down.Nav, PanelCommand.Back, 8, 4, false, 0);
        Assert.True(closed.Close);

        var inside = new PanelNav(false, PanelTab.Tips, 2, 4);
        var backToLibrary = PanelNavigator.Apply(inside, PanelCommand.Back, 3, 1, true, 10);
        Assert.False(backToLibrary.Close);
        Assert.True(backToLibrary.Nav.Library);

        var backClosesGame = PanelNavigator.Apply(inside, PanelCommand.Back, 3, 1, false, 10);
        Assert.True(backClosesGame.Close);
    }

    [Fact]
    public void TriggersScrollAndClamp()
    {
        var nav = new PanelNav(false, PanelTab.Tips, 0, 0);
        var down = PanelNavigator.Apply(nav, PanelCommand.ScrollDown, 1, 1, false, 3);
        Assert.Equal(1, down.Nav.Scroll);
        var capped = PanelNavigator.Apply(down.Nav with { Scroll = 3 }, PanelCommand.ScrollDown, 1, 1, false, 3);
        Assert.Equal(3, capped.Nav.Scroll);
    }
}

public class GameFreezeTests
{
    [Fact]
    public void SuspendAndResume_StayBalanced_AndASecondSuspendIsIgnored()
    {
        var root = Path.Combine(Path.GetTempPath(), "freeze-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "panel-suspend.pid");
        try
        {
            var ledger = new GameFreezeLedger();
            Assert.True(ledger.TryMarkSuspended(42, file));
            Assert.False(ledger.TryMarkSuspended(99, file));
            Assert.Equal("42", File.ReadAllText(file));
            Assert.Equal(1, ledger.Suspends);

            Assert.Equal(42, ledger.MarkResumed(file));
            Assert.Equal(1, ledger.Resumes);
            Assert.Null(ledger.MarkResumed(file));
            Assert.False(File.Exists(file));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ACrashedPid_IsReadBackForTheNextStart()
    {
        var root = Path.Combine(Path.GetTempPath(), "freeze-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var file = Path.Combine(root, "panel-suspend.pid");
        try
        {
            File.WriteAllText(file, "77");
            Assert.Equal(77, GameFreezeLedger.ReadCrashed(file));
            GameFreezeLedger.ClearCrashed(file);
            Assert.Null(GameFreezeLedger.ReadCrashed(file));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ExplorerAndTheAppAndAListedExe_AreNotFrozen()
    {
        Assert.False(GameFreeze.ShouldFreeze(@"C:\Windows\explorer.exe", "AchievementOverlay.exe", []));
        Assert.False(GameFreeze.ShouldFreeze(@"C:\App\AchievementOverlay.exe", "AchievementOverlay.exe", []));
        Assert.False(GameFreeze.ShouldFreeze(@"D:\Games\note.exe", "AchievementOverlay.exe", ["note"]));
        Assert.True(GameFreeze.ShouldFreeze(@"D:\Games\wukong.exe", "AchievementOverlay.exe", ["note.exe"]));
    }
}
