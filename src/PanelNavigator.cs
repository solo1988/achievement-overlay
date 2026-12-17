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
    ScrollDown,
    ScrollUp
}

/// <summary>Where the highlight sits. Library is the game grid; a game view is the three tabs.</summary>
public readonly record struct PanelNav(
    bool Library,
    PanelTab Tab,
    int Index,
    int Scroll,
    PanelFilter Filter = PanelFilter.All,
    bool Expanded = false);

public readonly record struct PanelMove(PanelNav Nav, bool Close, bool Confirm);

/// <summary>
/// Keyboard and gamepad share this. A list is one column. A game grid uses <paramref name="columns"/>.
/// Back on the top level closes; back inside a game opened from the library returns to the grid.
/// </summary>
public static class PanelNavigator
{
    public static PanelMove Apply(
        PanelNav nav,
        PanelCommand command,
        int count,
        int columns,
        bool openedFromLibrary,
        int maxScroll)
    {
        columns = Math.Max(1, columns);
        maxScroll = Math.Max(0, maxScroll);
        var index = count <= 0 ? 0 : Math.Clamp(nav.Index, 0, count - 1);
        var scroll = Math.Clamp(nav.Scroll, 0, maxScroll);
        nav = nav with { Index = index, Scroll = scroll };

        switch (command)
        {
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
            case PanelCommand.NextTab when nav.Library:
                return new PanelMove(nav with { Tab = Cycle(nav.Tab, 1), Index = 0, Scroll = 0, Expanded = false }, false, false);
            case PanelCommand.PreviousTab when nav.Library:
                return new PanelMove(nav with { Tab = Cycle(nav.Tab, -1), Index = 0, Scroll = 0, Expanded = false }, false, false);
            case PanelCommand.NextTab:
                return new PanelMove(nav with { Filter = CycleFilter(nav.Filter, 1), Index = 0, Scroll = 0, Expanded = false }, false, false);
            case PanelCommand.PreviousTab:
                return new PanelMove(nav with { Filter = CycleFilter(nav.Filter, -1), Index = 0, Scroll = 0, Expanded = false }, false, false);
            case PanelCommand.ScrollDown when !nav.Library:
                index = count == 0 ? 0 : Math.Min(count - 1, index + 5);
                return new PanelMove(nav with { Index = index, Expanded = false }, false, false);
            case PanelCommand.ScrollUp when !nav.Library:
                index = count == 0 ? 0 : Math.Max(0, index - 5);
                return new PanelMove(nav with { Index = index, Expanded = false }, false, false);
            case PanelCommand.ScrollDown:
                return new PanelMove(nav with { Scroll = Math.Min(maxScroll, scroll + 4) }, false, false);
            case PanelCommand.ScrollUp:
                return new PanelMove(nav with { Scroll = Math.Max(0, scroll - 4) }, false, false);
            case PanelCommand.Back when nav.Expanded:
                return new PanelMove(nav with { Expanded = false }, false, false);
            case PanelCommand.Back:
                if (!nav.Library && openedFromLibrary)
                    return new PanelMove(new PanelNav(true, PanelTab.Achievements, 0, 0), false, false);
                return new PanelMove(nav, true, false);
            case PanelCommand.Confirm:
                return new PanelMove(nav with { Index = index }, false, true);
        }

        return new PanelMove(nav with { Index = index }, false, false);
    }

    public static PanelTab Cycle(PanelTab tab, int delta)
    {
        var count = 3;
        var next = ((int)tab + delta) % count;
        if (next < 0)
            next += count;
        return (PanelTab)next;
    }

    public static PanelFilter CycleFilter(PanelFilter filter, int delta)
    {
        var next = ((int)filter + delta) % 3;
        if (next < 0)
            next += 3;
        return (PanelFilter)next;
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
