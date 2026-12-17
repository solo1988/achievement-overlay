using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AchievementOverlay;

/// <summary>NtSuspendProcess / NtResumeProcess. Each successful suspend must be paired with a resume.</summary>
public static class ProcessControl
{
    private const uint SuspendResume = 0x0800;

    public static bool TryForeground(out int pid, out string? path)
    {
        pid = 0;
        path = null;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return false;

        GetWindowThreadProcessId(hwnd, out pid);
        if (pid <= 0)
            return false;

        try
        {
            path = Process.GetProcessById(pid).MainModule?.FileName;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            path = null;
        }

        return true;
    }

    public static bool TrySuspend(int pid) => Call(pid, suspend: true);

    public static bool TryResume(int pid) => Call(pid, suspend: false);

    private static bool Call(int pid, bool suspend)
    {
        if (pid <= 0)
            return false;

        var handle = OpenProcess(SuspendResume, false, pid);
        if (handle == IntPtr.Zero)
            return false;

        try
        {
            var status = suspend ? NtSuspendProcess(handle) : NtResumeProcess(handle);
            return status == 0;
        }
        catch (Exception ex)
        {
            Logger.Warn($"Could not {(suspend ? "suspend" : "resume")} pid {pid}: {ex.Message}");
            return false;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [DllImport("user32")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);

    [DllImport("kernel32", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll")]
    private static extern int NtSuspendProcess(IntPtr handle);

    [DllImport("ntdll")]
    private static extern int NtResumeProcess(IntPtr handle);
}
