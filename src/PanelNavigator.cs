namespace AchievementOverlay;

public enum PanelTab
{
    Achievements,
    Tips,
    Screenshots
}

/// <summary>The in-game list filter. L1/R1 walk this; the library keeps its tabs.</summary>
public enum PanelFilter
{
    All,
    Obtained,
    NotObtained
}

public enum PanelSection
{
    Overview,
    Achievements,
    Useful
}

public enum LibraryShelf
{
    Current,
    Archive
}

/// <summary>Whether the library's highlight is on the game row or on the buttons below it.</summary>
public enum LibraryFocus
{
    Games,
    Actions
}

public enum LibraryAction
{
    Play,
    Achievements,
    Useful
}

public enum UsefulTab
{
    Maps,
    Guides
}

public enum PanelCommand
{
    Left,
    Right,
    Up,
    Down,
    Confirm,
    Back,
    NextTab,
    PreviousTab,
    NextSection,
    PreviousSection,
    NextLink,
    PreviousLink,
    ScrollDown,
    ScrollUp,
    PlayGame,
    LaunchGame
}

/// <summary>Which side of the in-game panel has the pad. The library grid does not use this.</summary>
public enum PanelPane
{
    List,
    Details
}

/// <summary>Where the highlight sits. Library is the game grid; a game view is the three tabs.</summary>
public readonly record struct PanelNav(
    bool Library,
    PanelTab Tab,
    int Index,
    int Scroll,
    PanelFilter Filter = PanelFilter.NotObtained,
    PanelPane Pane = PanelPane.List,
    int LinkIndex = -1,
    PanelSection Section = PanelSection.Achievements,
    UsefulTab Useful = UsefulTab.Maps,
    LibraryShelf Shelf = LibraryShelf.Current,
    LibraryFocus Focus = LibraryFocus.Games,
    LibraryAction Action = LibraryAction.Play);

public readonly record struct PanelMove(
    PanelNav Nav,
    bool Close,
    bool Confirm,
    bool OpenLink = false,
    LibraryAction? OpenLibraryAction = null);

/// <summary>
/// Keyboard and gamepad share this. A list is one column. The library row moves by
/// <paramref name="columns"/>, and down enters its buttons.
/// Back on the top level closes; back inside a game opened from the library returns to its row.
/// </summary>
public static class PanelNavigator
{
    public static PanelMove Apply(
        PanelNav nav,
        PanelCommand command,
        int count,
        int columns,
        bool openedFromLibrary,
        int maxScroll,
        int linkCount = 0,
        int page = 8)
    {
        columns = Math.Max(1, columns);
        maxScroll = Math.Max(0, maxScroll);
        page = Math.Max(1, page);
        var index = count <= 0 ? 0 : Math.Clamp(nav.Index, 0, count - 1);
        var scroll = Math.Clamp(nav.Scroll, 0, maxScroll);
        nav = nav with { Index = index, Scroll = scroll };
        var inDetails = !nav.Library && nav.Pane == PanelPane.Details;
        var usefulDetails = inDetails && nav.Section == PanelSection.Useful;
        var link = nav.LinkIndex < 0 ? 0 : nav.LinkIndex;

        if (nav.Library && command is PanelCommand.NextTab or PanelCommand.PreviousTab)
        {
            var shelf = nav.Shelf == LibraryShelf.Current ? LibraryShelf.Archive : LibraryShelf.Current;
            return new PanelMove(
                nav with
                {
                    Shelf = shelf,
                    Index = 0,
                    Scroll = 0,
                    Focus = LibraryFocus.Games,
                    Action = LibraryAction.Play
                },
                false,
                false);
        }

        if (nav.Library)
        {
            if (nav.Focus == LibraryFocus.Actions)
            {
                switch (command)
                {
                    case PanelCommand.Left:
                    case PanelCommand.Right:
                        return new PanelMove(
                            nav with
                            {
                                Action = CycleLibraryAction(nav.Action, command == PanelCommand.Right ? 1 : -1)
                            },
                            false,
                            false);
                    case PanelCommand.Confirm:
                        return new PanelMove(nav, false, false, OpenLibraryAction: nav.Action);
                    case PanelCommand.Up:
                    case PanelCommand.Back:
                        return new PanelMove(nav with { Focus = LibraryFocus.Games }, false, false);
                    default:
                        return new PanelMove(nav, false, false);
                }
            }

            if (command == PanelCommand.Down && count > 0)
                return new PanelMove(nav with { Focus = LibraryFocus.Actions }, false, false);
            if (command == PanelCommand.Up)
                return new PanelMove(nav, false, false);
        }

        switch (command)
        {
            case PanelCommand.NextSection when !nav.Library:
            case PanelCommand.PreviousSection when !nav.Library:
                var section = CycleSection(nav.Section, command == PanelCommand.NextSection ? 1 : -1, openedFromLibrary);
                return new PanelMove(nav with { Section = section, Index = 0, Scroll = 0, Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.Left when usefulDetails:
                if (columns > 1 && link > 0 && link % columns != 0)
                    return new PanelMove(nav with { LinkIndex = link - 1 }, false, false);
                return new PanelMove(nav with { Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.Right when usefulDetails && linkCount > 0:
                return new PanelMove(nav with { LinkIndex = Math.Min(linkCount - 1, link + 1) }, false, false);
            case PanelCommand.Up when usefulDetails && linkCount > 0:
                return new PanelMove(nav with { LinkIndex = Math.Max(0, link - columns) }, false, false);
            case PanelCommand.Down when usefulDetails && linkCount > 0:
                return new PanelMove(nav with { LinkIndex = Math.Min(linkCount - 1, link + columns) }, false, false);
            case PanelCommand.Confirm when usefulDetails && linkCount > 0 && nav.LinkIndex >= 0:
                return new PanelMove(nav, false, false, true);
            case PanelCommand.Back when usefulDetails:
                return new PanelMove(nav with { Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.Right when !nav.Library && nav.Section == PanelSection.Useful && nav.Pane == PanelPane.List:
            case PanelCommand.Confirm when !nav.Library && nav.Section == PanelSection.Useful && nav.Pane == PanelPane.List:
                return new PanelMove(nav with { Pane = PanelPane.Details, Scroll = 0, LinkIndex = linkCount > 0 ? 0 : -1 }, false, false);
            case PanelCommand.Left when inDetails:
            case PanelCommand.Back when inDetails:
                return new PanelMove(nav with { Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.Right when !nav.Library && nav.Pane == PanelPane.List:
            case PanelCommand.Confirm when !nav.Library && nav.Pane == PanelPane.List:
                return new PanelMove(EnterDetails(nav), false, false);
            case PanelCommand.Up when inDetails:
                return new PanelMove(nav with { Scroll = Math.Max(0, scroll - 1) }, false, false);
            case PanelCommand.Down when inDetails:
                return new PanelMove(nav with { Scroll = Math.Min(maxScroll, scroll + 1) }, false, false);
            case PanelCommand.ScrollUp when inDetails:
                return new PanelMove(nav with { Scroll = Math.Max(0, scroll - page) }, false, false);
            case PanelCommand.ScrollDown when inDetails:
                return new PanelMove(nav with { Scroll = Math.Min(maxScroll, scroll + page) }, false, false);
            case PanelCommand.NextLink when inDetails && linkCount > 0:
                return new PanelMove(nav with { LinkIndex = NextLink(nav.LinkIndex, linkCount, 1) }, false, false);
            case PanelCommand.PreviousLink when inDetails && linkCount > 0:
                return new PanelMove(nav with { LinkIndex = NextLink(nav.LinkIndex, linkCount, -1) }, false, false);
            case PanelCommand.Confirm when inDetails && nav.LinkIndex >= 0 && linkCount > 0:
                return new PanelMove(nav, false, false, true);
            case PanelCommand.Confirm when inDetails:
                return new PanelMove(nav, false, true);
            case PanelCommand.NextTab when inDetails:
            case PanelCommand.PreviousTab when inDetails:
                return new PanelMove(nav, false, false);
            case PanelCommand.NextTab when !nav.Library && nav.Section == PanelSection.Useful:
                return new PanelMove(nav with { Useful = nav.Useful == UsefulTab.Maps ? UsefulTab.Guides : UsefulTab.Maps, Index = 0, Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.PreviousTab when !nav.Library && nav.Section == PanelSection.Useful:
                return new PanelMove(nav with { Useful = nav.Useful == UsefulTab.Guides ? UsefulTab.Maps : UsefulTab.Guides, Index = 0, Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.NextTab:
                return new PanelMove(nav with { Filter = CycleFilter(nav.Filter, 1), Index = 0, Scroll = 0, Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.PreviousTab:
                return new PanelMove(nav with { Filter = CycleFilter(nav.Filter, -1), Index = 0, Scroll = 0, Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.Left:
                if (columns > 1 && index > 0)
                    index--;
                break;
            case PanelCommand.Right:
                if (columns > 1 && index + 1 < count)
                    index++;
                break;
            case PanelCommand.Up:
                if (count == 0)
                    break;
                index = columns > 1 ? Math.Max(0, index - columns) : Math.Max(0, index - 1);
                break;
            case PanelCommand.Down:
                if (count == 0)
                    break;
                index = columns > 1 ? Math.Min(count - 1, index + columns) : Math.Min(count - 1, index + 1);
                break;
            case PanelCommand.ScrollDown when !nav.Library:
                index = count == 0 ? 0 : Math.Min(count - 1, index + page);
                return new PanelMove(nav with { Index = index, Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.ScrollUp when !nav.Library:
                index = count == 0 ? 0 : Math.Max(0, index - page);
                return new PanelMove(nav with { Index = index, Pane = PanelPane.List, LinkIndex = -1 }, false, false);
            case PanelCommand.ScrollDown:
                return new PanelMove(nav with { Scroll = Math.Min(maxScroll, scroll + page) }, false, false);
            case PanelCommand.ScrollUp:
                return new PanelMove(nav with { Scroll = Math.Max(0, scroll - page) }, false, false);
            case PanelCommand.Back:
                if (!nav.Library && openedFromLibrary)
                    return new PanelMove(nav with { Library = true, Index = 0, Scroll = 0, Pane = PanelPane.List, LinkIndex = -1 }, false, false);
                return new PanelMove(nav, true, false);
            case PanelCommand.Confirm:
                return new PanelMove(nav with { Index = index }, false, true);
        }

        return new PanelMove(nav with { Index = index }, false, false);
    }

    private static PanelNav EnterDetails(PanelNav nav)
        => nav with { Pane = PanelPane.Details, Scroll = 0, LinkIndex = -1 };

    /// <summary>From no link, the first step lands on the end the direction points at.</summary>
    public static int NextLink(int current, int count, int delta)
    {
        if (count <= 0)
            return -1;
        if (current < 0)
            return delta < 0 ? count - 1 : 0;
        var next = (current + delta) % count;
        if (next < 0)
            next += count;
        return next;
    }

    public static PanelTab Cycle(PanelTab tab, int delta)
    {
        var count = 3;
        var next = ((int)tab + delta) % count;
        if (next < 0)
            next += count;
        return (PanelTab)next;
    }

    /// <summary>
    /// The filter the panel should open on. <c>Remember</c> uses the last filter the user left on.
    /// </summary>
    public static PanelFilter OpeningFilter(string? mode, string? last)
    {
        var name = string.Equals(mode, "Remember", StringComparison.OrdinalIgnoreCase) ? last : mode;
        return Enum.TryParse<PanelFilter>(name, ignoreCase: true, out var filter) ? filter : PanelFilter.NotObtained;
    }

    /// <summary>Неполученные, then Полученные, then Все. The panel opens on the first unless settings say otherwise.</summary>
    public static readonly PanelFilter[] FilterOrder = [PanelFilter.NotObtained, PanelFilter.Obtained, PanelFilter.All];

    public static readonly LibraryAction[] ActionOrder =
        [LibraryAction.Play, LibraryAction.Achievements, LibraryAction.Useful];

    public static LibraryAction CycleLibraryAction(LibraryAction action, int delta)
    {
        var index = Array.IndexOf(ActionOrder, action);
        if (index < 0)
            index = 0;
        var next = (index + delta) % ActionOrder.Length;
        if (next < 0)
            next += ActionOrder.Length;
        return ActionOrder[next];
    }

    public static PanelSection CycleSection(PanelSection section, int delta, bool includeOverview)
    {
        var order = includeOverview
            ? new[] { PanelSection.Overview, PanelSection.Achievements, PanelSection.Useful }
            : new[] { PanelSection.Achievements, PanelSection.Useful };
        if (!includeOverview && section == PanelSection.Overview)
            section = PanelSection.Achievements;
        var index = Array.IndexOf(order, section);
        if (index < 0)
            index = 0;
        var next = (index + delta) % order.Length;
        if (next < 0)
            next += order.Length;
        return order[next];
    }

    public static PanelFilter CycleFilter(PanelFilter filter, int delta)
    {
        var index = Array.IndexOf(FilterOrder, filter);
        if (index < 0)
            index = 0;
        var next = (index + delta) % FilterOrder.Length;
        if (next < 0)
            next += FilterOrder.Length;
        return FilterOrder[next];
    }

    public static AchievementVisibility ToVisibility(PanelFilter filter) => filter switch
    {
        PanelFilter.Obtained => AchievementVisibility.Obtained,
        PanelFilter.NotObtained => AchievementVisibility.NotObtained,
        _ => AchievementVisibility.All
    };

    public static string FilterTitle(PanelFilter filter) => filter switch
    {
        PanelFilter.Obtained => "Полученные",
        PanelFilter.NotObtained => "Неполученные",
        _ => "Все"
    };

    /// <summary>
    /// Every achievement the current-game window would list, under the same filter.
    /// Nothing here drops a tail of the schema.
    /// </summary>
    public static IReadOnlyList<AchievementRow> Rows(GameAchievementList game, PanelFilter filter)
        => AchievementCatalog.Filter(game.Achievements, ToVisibility(filter));

    public static string TabTitle(PanelTab tab) => tab switch
    {
        PanelTab.Tips => "Подсказки",
        PanelTab.Screenshots => "Скриншоты",
        _ => "Ачивки"
    };
}
