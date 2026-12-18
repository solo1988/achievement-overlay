using System.Runtime.InteropServices;

namespace AchievementOverlay;

public readonly record struct GamepadState(
    bool Connected,
    GamepadButtons Buttons,
    short StickX,
    short StickY,
    byte LeftTrigger,
    byte RightTrigger,
    short RightStickX = 0,
    short RightStickY = 0);

/// <summary>
/// Polls controller 0. Disconnected waits are long, so an idle machine does not spin.
/// xinput1_4 is tried first, then xinput9_1_0.
/// </summary>
public sealed class XInputPoller : IDisposable
{
    private readonly Action<GamepadState> _onState;
    private readonly Thread _thread;
    private volatile bool _stop;

    public XInputPoller(Action<GamepadState> onState)
    {
        _onState = onState;
        _thread = new Thread(Loop) { IsBackground = true, Name = "XInput" };
    }

    public void Start()
    {
        if (!_thread.IsAlive)
            _thread.Start();
    }

    public void Dispose() => _stop = true;

    private void Loop()
    {
        var wasConnected = false;
        while (!_stop)
        {
            var connected = XInputDevices.TryGetState(0, out var state);
            if (connected)
            {
                wasConnected = true;
                _onState(state);
                Thread.Sleep(16);
            }
            else
            {
                if (wasConnected)
                {
                    wasConnected = false;
                    _onState(new GamepadState(false, GamepadButtons.None, 0, 0, 0, 0));
                }

                Thread.Sleep(500);
            }
        }
    }
}

static class XInputDevices
{
    private static XInputGetState? _get;
    private static bool _probed;

    public static bool TryGetState(int user, out GamepadState state)
    {
        state = default;
        Probe();
        if (_get == null)
            return false;

        var native = new XInputState();
        var code = _get(user, ref native);
        if (code != 0)
            return false;

        var pad = native.Gamepad;
        state = new GamepadState(
            true,
            (GamepadButtons)pad.Buttons,
            pad.ThumbLX,
            pad.ThumbLY,
            pad.LeftTrigger,
            pad.RightTrigger,
            pad.ThumbRX,
            pad.ThumbRY);
        return true;
    }

    private static void Probe()
    {
        if (_probed)
            return;
        _probed = true;
        _get = Bind("xinput1_4.dll") ?? Bind("xinput9_1_0.dll");
        if (_get == null)
            Logger.Info("XInput is not available");
    }

    private static XInputGetState? Bind(string dll)
    {
        try
        {
            var module = LoadLibrary(dll);
            if (module == IntPtr.Zero)
                return null;
            var proc = GetProcAddress(module, "XInputGetState");
            if (proc == IntPtr.Zero)
                return null;
            return Marshal.GetDelegateForFunctionPointer<XInputGetState>(proc);
        }
        catch (Exception ex)
        {
            Logger.Info($"XInput {dll}: {ex.GetType().Name}");
            return null;
        }
    }

    private delegate uint XInputGetState(int user, ref XInputState state);

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint Packet;
        public XInputGamepad Gamepad;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibrary(string name);

    [DllImport("kernel32", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);
}
