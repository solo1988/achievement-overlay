namespace AchievementOverlay;

/// <summary>XInput button bits. Guide is not among them: the API does not report it.</summary>
[Flags]
public enum GamepadButtons : ushort
{
    None = 0,
    DPadUp = 0x0001,
    DPadDown = 0x0002,
    DPadLeft = 0x0004,
    DPadRight = 0x0008,
    Menu = 0x0010,
    View = 0x0020,
    LeftStick = 0x0040,
    RightStick = 0x0080,
    LB = 0x0100,
    RB = 0x0200,
    A = 0x1000,
    B = 0x2000,
    X = 0x4000,
    Y = 0x8000
}

/// <summary>How the panel is opened from a controller. Guide is not an option.</summary>
public enum GamepadCombo
{
    ViewMenu,
    LbRbView,
    ViewHold,
    MenuHold,
    LbRb
}

/// <summary>
/// Fires once when the chosen buttons have been held for the configured time, and not again until
/// they are released. Time is supplied by the caller, so a test can step it.
/// </summary>
public sealed class ComboDetector
{
    private long _heldSinceMs = -1;
    private bool _fired;

    public bool Tick(GamepadButtons buttons, long nowMs, GamepadCombo combo, int holdMs)
    {
        if (!Held(buttons, combo))
        {
            _heldSinceMs = -1;
            _fired = false;
            return false;
        }

        if (_heldSinceMs < 0)
            _heldSinceMs = nowMs;

        if (_fired)
            return false;

        if (nowMs - _heldSinceMs < Math.Max(0, holdMs))
            return false;

        _fired = true;
        return true;
    }

    public static bool Held(GamepadButtons buttons, GamepadCombo combo) => combo switch
    {
        GamepadCombo.ViewMenu => Has(buttons, GamepadButtons.View | GamepadButtons.Menu),
        GamepadCombo.LbRbView => Has(buttons, GamepadButtons.LB | GamepadButtons.RB | GamepadButtons.View),
        GamepadCombo.ViewHold => Has(buttons, GamepadButtons.View),
        GamepadCombo.MenuHold => Has(buttons, GamepadButtons.Menu),
        GamepadCombo.LbRb => Has(buttons, GamepadButtons.LB | GamepadButtons.RB),
        _ => false
    };

    private static bool Has(GamepadButtons buttons, GamepadButtons required)
        => (buttons & required) == required;

    public static string Label(GamepadCombo combo) => combo switch
    {
        GamepadCombo.LbRbView => "LB + RB + View",
        GamepadCombo.ViewHold => "Удерживать View",
        GamepadCombo.MenuHold => "Удерживать Menu",
        GamepadCombo.LbRb => "LB + RB",
        _ => "View + Menu"
    };

    public static IReadOnlyList<PanelCommand> Edges(GamepadButtons previous, GamepadButtons current)
    {
        var list = new List<PanelCommand>();
        void Rise(GamepadButtons bit, PanelCommand command)
        {
            if ((previous & bit) == 0 && (current & bit) != 0)
                list.Add(command);
        }

        Rise(GamepadButtons.A, PanelCommand.Confirm);
        Rise(GamepadButtons.B, PanelCommand.Back);
        Rise(GamepadButtons.X, PanelCommand.PlayGame);
        Rise(GamepadButtons.Y, PanelCommand.NextLink);
        Rise(GamepadButtons.LB, PanelCommand.PreviousTab);
        Rise(GamepadButtons.RB, PanelCommand.NextTab);
        Rise(GamepadButtons.DPadLeft, PanelCommand.Left);
        Rise(GamepadButtons.DPadRight, PanelCommand.Right);
        Rise(GamepadButtons.DPadUp, PanelCommand.Up);
        Rise(GamepadButtons.DPadDown, PanelCommand.Down);
        return list;
    }

    public static bool TryParse(string? text, out GamepadCombo combo)
    {
        if (Enum.TryParse(text, ignoreCase: true, out combo))
            return true;
        combo = GamepadCombo.ViewMenu;
        return false;
    }
}

/// <summary>
/// A single Menu press opens the selected library game. Menu also takes part in the hold combo that
/// opens and closes the panel, so a combo suppresses the release of the press that caused it: opening
/// the panel with View+Menu must not immediately launch the first game when the button comes up.
/// </summary>
public sealed class MenuTapTracker
{
    private bool _held;
    private bool _suppressed;

    public void Reset()
    {
        _held = false;
        _suppressed = false;
    }

    public void NoteComboFired(GamepadButtons buttons)
    {
        if ((buttons & GamepadButtons.Menu) != 0)
            _suppressed = true;
    }

    /// <summary>True on the tick Menu is released, unless the press was consumed by a combo.</summary>
    public bool Tick(GamepadButtons buttons)
    {
        if ((buttons & GamepadButtons.Menu) != 0)
        {
            _held = true;
            return false;
        }

        var launch = _held && !_suppressed;
        _held = false;
        _suppressed = false;
        return launch;
    }
}

/// <summary>Left stick to a direction, with a repeat so a held stick does not race.</summary>
public sealed class StickRepeater
{
    public const int Deadzone = 8000;
    private PanelCommand? _held;
    private long _nextMs;

    public PanelCommand? Tick(short x, short y, long nowMs)
    {
        var command = Direction(x, y);
        if (command == null)
        {
            _held = null;
            return null;
        }

        if (_held != command)
        {
            _held = command;
            _nextMs = nowMs + 200;
            return command;
        }

        if (nowMs < _nextMs)
            return null;

        _nextMs = nowMs + 140;
        return command;
    }

    public static PanelCommand? Direction(short x, short y)
    {
        var ax = Math.Abs((int)x);
        var ay = Math.Abs((int)y);
        if (ax < Deadzone && ay < Deadzone)
            return null;
        if (ax >= ay)
            return x < 0 ? PanelCommand.Left : PanelCommand.Right;
        return y > 0 ? PanelCommand.Up : PanelCommand.Down;
    }
}
