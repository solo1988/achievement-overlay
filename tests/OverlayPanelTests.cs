using System.IO;
using AchievementOverlay;
using Xunit;

namespace AchievementOverlay.Tests;

public class ComboDetectorTests
{
    [Fact]
    public void MenuTap_LaunchesOnRelease_ButAComboPressDoesNot()
    {
        var tap = new MenuTapTracker();

        Assert.False(tap.Tick(GamepadButtons.Menu));
        Assert.True(tap.Tick(GamepadButtons.None));
        Assert.False(tap.Tick(GamepadButtons.None));

        tap.NoteComboFired(GamepadButtons.View | GamepadButtons.Menu);
        Assert.False(tap.Tick(GamepadButtons.View | GamepadButtons.Menu));
        Assert.False(tap.Tick(GamepadButtons.View));
        Assert.False(tap.Tick(GamepadButtons.None));

        Assert.False(tap.Tick(GamepadButtons.Menu));
        Assert.True(tap.Tick(GamepadButtons.None));
    }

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
        Assert.Equal(new[] { PanelCommand.PlayGame }, ComboDetector.Edges(GamepadButtons.None, GamepadButtons.X));
        Assert.Equal(new[] { PanelCommand.NextLink }, ComboDetector.Edges(GamepadButtons.None, GamepadButtons.Y));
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

        var filtered = PanelNavigator.Apply(nav with { Index = 3 }, PanelCommand.NextTab, 5, 1, false, 10);
        Assert.Equal(PanelFilter.Obtained, filtered.Nav.Filter);
        Assert.Equal(0, filtered.Nav.Index);
        Assert.Equal(PanelPane.List, filtered.Nav.Pane);

        var library = new PanelNav(true, PanelTab.Achievements, 2, 0);
        var archived = PanelNavigator.Apply(library, PanelCommand.NextTab, 20, 3, false, 10, page: 1);
        Assert.True(archived.Nav.Library);
        Assert.Equal(LibraryShelf.Archive, archived.Nav.Shelf);
        Assert.Equal(0, archived.Nav.Index);
        Assert.Equal(LibraryShelf.Current, PanelNavigator.Apply(archived.Nav, PanelCommand.PreviousTab, 20, 3, false, 10, page: 1).Nav.Shelf);
        Assert.Equal(PanelTab.Screenshots, PanelNavigator.Cycle(PanelTab.Tips, 1));
        Assert.Equal(PanelTab.Screenshots, PanelNavigator.Cycle(PanelTab.Achievements, -1));
    }

    [Fact]
    public void FilterOrder_StartsOnNotObtained_ThenObtained_ThenAll()
    {
        Assert.Equal(
            new[] { PanelFilter.NotObtained, PanelFilter.Obtained, PanelFilter.All },
            PanelNavigator.FilterOrder);
        Assert.Equal(PanelFilter.NotObtained, new PanelNav(false, PanelTab.Achievements, 0, 0).Filter);

        Assert.Equal(PanelFilter.Obtained, PanelNavigator.CycleFilter(PanelFilter.NotObtained, 1));
        Assert.Equal(PanelFilter.All, PanelNavigator.CycleFilter(PanelFilter.Obtained, 1));
        Assert.Equal(PanelFilter.NotObtained, PanelNavigator.CycleFilter(PanelFilter.All, 1));
        Assert.Equal(PanelFilter.All, PanelNavigator.CycleFilter(PanelFilter.NotObtained, -1));

        var empty = PanelNavigator.Apply(new PanelNav(false, PanelTab.Achievements, 0, 0), PanelCommand.Down, 0, 1, false, 0);
        Assert.Equal(PanelFilter.NotObtained, empty.Nav.Filter);
        Assert.False(empty.Close);
    }

    [Fact]
    public void DetailsPane_ScrollsAndCyclesLinks_AndBackReturnsToTheList()
    {
        var list = new PanelNav(false, PanelTab.Achievements, 2, 0);
        var entered = PanelNavigator.Apply(list, PanelCommand.Right, 10, 1, false, 100, linkCount: 3);
        Assert.Equal(PanelPane.Details, entered.Nav.Pane);
        Assert.Equal(2, entered.Nav.Index);
        Assert.Equal(-1, entered.Nav.LinkIndex);
        Assert.False(entered.Confirm);

        var byA = PanelNavigator.Apply(list, PanelCommand.Confirm, 10, 1, false, 100, linkCount: 3);
        Assert.Equal(PanelPane.Details, byA.Nav.Pane);
        Assert.False(byA.OpenLink);

        var moved = PanelNavigator.Apply(list, PanelCommand.Down, 10, 1, false, 100);
        Assert.Equal(3, moved.Nav.Index);
        Assert.Equal(PanelPane.List, moved.Nav.Pane);

        var scrolled = PanelNavigator.Apply(entered.Nav, PanelCommand.Down, 10, 1, false, 100, 3);
        Assert.Equal(1, scrolled.Nav.Scroll);
        Assert.Equal(2, scrolled.Nav.Index);
        Assert.Equal(PanelPane.Details, scrolled.Nav.Pane);

        var page = PanelNavigator.Apply(entered.Nav, PanelCommand.ScrollDown, 10, 1, false, 100, 3, page: 8);
        Assert.Equal(8, page.Nav.Scroll);

        var first = PanelNavigator.Apply(entered.Nav, PanelCommand.NextLink, 10, 1, false, 100, 3);
        Assert.Equal(0, first.Nav.LinkIndex);
        var second = PanelNavigator.Apply(first.Nav, PanelCommand.NextLink, 10, 1, false, 100, 3);
        Assert.Equal(1, second.Nav.LinkIndex);
        var wrapped = PanelNavigator.Apply(first.Nav, PanelCommand.PreviousLink, 10, 1, false, 100, 3);
        Assert.Equal(2, wrapped.Nav.LinkIndex);

        var open = PanelNavigator.Apply(first.Nav, PanelCommand.Confirm, 10, 1, false, 100, 3);
        Assert.True(open.OpenLink);
        Assert.False(open.Close);

        var filterStays = PanelNavigator.Apply(entered.Nav, PanelCommand.NextTab, 10, 1, false, 100, 3);
        Assert.Equal(PanelFilter.NotObtained, filterStays.Nav.Filter);
        Assert.Equal(PanelPane.Details, filterStays.Nav.Pane);

        var returned = PanelNavigator.Apply(entered.Nav, PanelCommand.Left, 10, 1, false, 100, 3);
        Assert.Equal(PanelPane.List, returned.Nav.Pane);
        Assert.False(returned.Close);
        var byB = PanelNavigator.Apply(entered.Nav, PanelCommand.Back, 10, 1, false, 100, 3);
        Assert.Equal(PanelPane.List, byB.Nav.Pane);
        Assert.True(PanelNavigator.Apply(byB.Nav, PanelCommand.Back, 10, 1, false, 100, 3).Close);
    }

    [Fact]
    public void InGameList_IsTheFullCatalog_UnderTheSameFilterAsTheListWindow()
    {
        var rows = new List<AchievementRow>();
        for (var i = 0; i < 20; i++)
        {
            rows.Add(new AchievementRow
            {
                ApiName = "A" + i,
                DisplayName = "Name " + i,
                Description = "Desc " + i,
                Earned = i < 7,
                EarnedTime = i < 7 ? 1_700_000_000 + i : 0,
                Progress = 0,
                MaxProgress = 0,
                HasProgress = false
            });
        }

        var game = new GameAchievementList { AppId = "1", GameName = "Game", Achievements = rows };
        Assert.Equal(20, PanelNavigator.Rows(game, PanelFilter.All).Count);
        Assert.Equal(AchievementCatalog.Filter(rows, AchievementVisibility.Obtained).Count, PanelNavigator.Rows(game, PanelFilter.Obtained).Count);
        Assert.Equal(13, PanelNavigator.Rows(game, PanelFilter.NotObtained).Count);
        Assert.Equal(PanelFilter.Obtained, PanelNavigator.CycleFilter(PanelFilter.All, -1));

        var locked = new AchievementRow
        {
            ApiName = "L", DisplayName = "Locked", Description = "", Earned = false,
            EarnedTime = 0, Progress = 1, MaxProgress = 4, HasProgress = true,
            IconPath = "color.png", IconGrayPath = "gray.png"
        };
        var earned = new AchievementRow
        {
            ApiName = "E", DisplayName = "Earned", Description = "", Earned = true,
            EarnedTime = 1_700_000_000, Progress = 0, MaxProgress = 0, HasProgress = false,
            IconPath = "color.png", IconGrayPath = "gray.png"
        };
        Assert.Equal("gray.png", AchievementRowView.ChooseIconPath(locked));
        Assert.Equal("color.png", AchievementRowView.ChooseIconPath(earned));
        Assert.Null(AchievementRowView.LoadIcon("not-a-rooted-path"));
    }

    [Fact]
    public void LibraryRowMovesByOne_AndDownEntersTheButtons()
    {
        var nav = new PanelNav(true, PanelTab.Achievements, 0, 0);
        var right = PanelNavigator.Apply(nav, PanelCommand.Right, 8, 8, false, 0);
        Assert.Equal(1, right.Nav.Index);
        var down = PanelNavigator.Apply(right.Nav, PanelCommand.Down, 8, 8, false, 0);
        Assert.Equal(LibraryFocus.Actions, down.Nav.Focus);
        Assert.Equal(1, down.Nav.Index);
        Assert.False(down.Close);

        var backToGames = PanelNavigator.Apply(down.Nav, PanelCommand.Back, 8, 8, false, 0);
        Assert.False(backToGames.Close);
        Assert.Equal(LibraryFocus.Games, backToGames.Nav.Focus);

        var closed = PanelNavigator.Apply(backToGames.Nav, PanelCommand.Back, 8, 8, false, 0);
        Assert.True(closed.Close);

        var inside = new PanelNav(false, PanelTab.Tips, 2, 4);
        var backToLibrary = PanelNavigator.Apply(inside, PanelCommand.Back, 3, 1, true, 10);
        Assert.False(backToLibrary.Close);
        Assert.True(backToLibrary.Nav.Library);
        Assert.Equal(PanelSection.Overview, PanelNavigator.CycleSection(PanelSection.Achievements, -1, true));
        Assert.Equal(PanelSection.Useful, PanelNavigator.CycleSection(PanelSection.Achievements, 1, true));
        Assert.Equal(PanelSection.Overview, PanelNavigator.CycleSection(PanelSection.Useful, 1, true));
        Assert.Equal(PanelSection.Useful, PanelNavigator.CycleSection(PanelSection.Achievements, 1, false));
        Assert.Equal(PanelSection.Achievements, PanelNavigator.CycleSection(PanelSection.Useful, 1, false));
        Assert.Equal(PanelSection.Useful, PanelNavigator.CycleSection(PanelSection.Achievements, -1, false));
        Assert.NotEqual(PanelSection.Overview, PanelNavigator.CycleSection(PanelSection.Overview, 1, false));
        Assert.NotEqual(PanelSection.Overview, PanelNavigator.CycleSection(PanelSection.Overview, -1, false));

        var libraryGame = new PanelNav(false, PanelTab.Achievements, 0, 0, Section: PanelSection.Overview);
        var fromOverview = PanelNavigator.Apply(libraryGame, PanelCommand.NextSection, 3, 1, true, 0);
        Assert.Equal(PanelSection.Achievements, fromOverview.Nav.Section);
        var inGame = new PanelNav(false, PanelTab.Achievements, 0, 0, Section: PanelSection.Achievements);
        var inGameNext = PanelNavigator.Apply(inGame, PanelCommand.NextSection, 3, 1, false, 0);
        Assert.Equal(PanelSection.Useful, inGameNext.Nav.Section);
        var inGameWrap = PanelNavigator.Apply(inGameNext.Nav, PanelCommand.NextSection, 3, 1, false, 0);
        Assert.Equal(PanelSection.Achievements, inGameWrap.Nav.Section);
        Assert.NotEqual(PanelSection.Overview, inGameWrap.Nav.Section);

        var backClosesGame = PanelNavigator.Apply(inside, PanelCommand.Back, 3, 1, false, 10);
        Assert.True(backClosesGame.Close);
    }

    [Fact]
    public void LibraryActions_AreOpenedDirectly_AndShelfChangesResetTheFocus()
    {
        var library = new PanelNav(true, PanelTab.Achievements, 0, 0);
        var actions = PanelNavigator.Apply(library, PanelCommand.Down, 3, 3, false, 0).Nav;
        Assert.Equal(LibraryFocus.Actions, actions.Focus);
        Assert.Equal(LibraryAction.Play, actions.Action);

        var confirm = PanelNavigator.Apply(actions, PanelCommand.Confirm, 3, 3, false, 0);
        Assert.False(confirm.Confirm);
        Assert.False(confirm.Close);
        Assert.Equal(LibraryAction.Play, confirm.OpenLibraryAction);

        var achievements = PanelNavigator.Apply(actions, PanelCommand.Right, 3, 3, false, 0).Nav;
        Assert.Equal(LibraryAction.Achievements, achievements.Action);
        var openAchievements = PanelNavigator.Apply(achievements, PanelCommand.Confirm, 3, 3, false, 0);
        Assert.Equal(LibraryAction.Achievements, openAchievements.OpenLibraryAction);

        var useful = PanelNavigator.Apply(achievements, PanelCommand.Right, 3, 3, false, 0).Nav;
        Assert.Equal(LibraryAction.Useful, useful.Action);
        var openUseful = PanelNavigator.Apply(useful, PanelCommand.Confirm, 3, 3, false, 0);
        Assert.Equal(LibraryAction.Useful, openUseful.OpenLibraryAction);
        Assert.Equal(
            LibraryAction.Play,
            PanelNavigator.Apply(useful, PanelCommand.Right, 3, 3, false, 0).Nav.Action);
        Assert.Equal(
            LibraryAction.Useful,
            PanelNavigator.Apply(actions, PanelCommand.Left, 3, 3, false, 0).Nav.Action);

        var up = PanelNavigator.Apply(useful, PanelCommand.Up, 3, 3, false, 0);
        Assert.Equal(LibraryFocus.Games, up.Nav.Focus);
        Assert.False(up.Close);

        var shelf = PanelNavigator.Apply(useful, PanelCommand.NextTab, 3, 3, false, 0);
        Assert.Equal(LibraryShelf.Archive, shelf.Nav.Shelf);
        Assert.Equal(LibraryFocus.Games, shelf.Nav.Focus);
        Assert.Equal(LibraryAction.Play, shelf.Nav.Action);
        Assert.False(shelf.OpenLibraryAction.HasValue);

        var empty = PanelNavigator.Apply(library, PanelCommand.Down, 0, 1, false, 0).Nav;
        Assert.Equal(LibraryFocus.Games, empty.Focus);
    }

    [Fact]
    public void TriggersScrollAndClamp()
    {
        var nav = new PanelNav(false, PanelTab.Achievements, 0, 0);
        var down = PanelNavigator.Apply(nav, PanelCommand.ScrollDown, 20, 1, false, 3, page: 5);
        Assert.Equal(5, down.Nav.Index);
        Assert.Equal(PanelPane.List, down.Nav.Pane);
        var capped = PanelNavigator.Apply(nav with { Index = 18 }, PanelCommand.ScrollDown, 20, 1, false, 3);
        Assert.Equal(19, capped.Nav.Index);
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
