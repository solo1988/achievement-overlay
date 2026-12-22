using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace AchievementOverlay;

public enum PowerAction
{
    Shutdown,
    Sleep
}

/// <summary>
/// The buttons of the power menu while it is open. X is PlayGame and Y is NextLink because the
/// gamepad and keyboard share the panel's command vocabulary. B (Back) closes only the dialog,
/// so the library stays where it was.
/// </summary>
public static class PowerMenu
{
    public static PowerAction? ActionFor(PanelCommand command) => command switch
    {
        PanelCommand.PlayGame => PowerAction.Shutdown,
        PanelCommand.NextLink => PowerAction.Sleep,
        _ => null
    };

    public static bool IsCancel(PanelCommand command) => command == PanelCommand.Back;
}

/// <summary>
/// Windows calls behind the power menu. Kept apart from the window so the dialog can be tested
/// without touching the real power state: the window takes the executor as a constructor argument.
/// </summary>
public static class PowerControl
{
    public static bool Execute(PowerAction action) => action switch
    {
        PowerAction.Shutdown => Shutdown(),
        PowerAction.Sleep => Sleep(),
        _ => false
    };

    public static bool Shutdown()
    {
        try
        {
            using var process = Process.Start(ShutdownStartInfo());
            return process != null;
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not shut down: {ex.Message}");
            return false;
        }
    }

    /// <summary>Immediate, graceful shutdown. /t 0 is the smallest delay Windows accepts.</summary>
    public const string ShutdownArguments = "/s /t 0";

    public static ProcessStartInfo ShutdownStartInfo() => new(
        Path.Combine(Environment.SystemDirectory, "shutdown.exe"), ShutdownArguments)
    {
        CreateNoWindow = true,
        UseShellExecute = false
    };

    public static bool Sleep()
    {
        try
        {
            return SetSuspendState(false, false, false);
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not sleep: {ex.Message}");
            return false;
        }
    }

    [DllImport("powrprof.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool SetSuspendState(
        [MarshalAs(UnmanagedType.U1)] bool hibernate,
        [MarshalAs(UnmanagedType.U1)] bool forceCritical,
        [MarshalAs(UnmanagedType.U1)] bool disableWakeEvent);
}
