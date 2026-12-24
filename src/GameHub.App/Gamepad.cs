using System.Windows.Threading;

namespace GameHub.App;

[Flags]
public enum Pad : ushort
{
    None = 0, Up = 1, Down = 2, Left = 4, Right = 8, Menu = 0x10, LeftShoulder = 0x100, RightShoulder = 0x200,
    A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000,
}

/// <summary>Reads the first connected controller. Only runs while the stage is open.</summary>
public sealed class Gamepad : IDisposable
{
    private const short StickThreshold = 16000;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
    private uint? _user;
    private long _nextScan, _repeatAt;
    private Pad _held;

    public event Action<Pad>? Pressed;

    public Gamepad()
    {
        // Buttons already down when the stage opens belong to whatever came before.
        _held = Read();
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    private void Poll()
    {
        var now = Environment.TickCount64;
        var buttons = Read();
        var fresh = buttons & ~_held;
        if (fresh != 0) _repeatAt = now + 380;
        else if ((buttons & (Pad.Left | Pad.Right)) != 0 && now >= _repeatAt)
        {
            fresh = buttons & (Pad.Left | Pad.Right);
            _repeatAt = now + 110;
        }
        _held = buttons;
        if (fresh != 0) Pressed?.Invoke(fresh);
    }

    private Pad Read()
    {
        Native.XInputState state;
        if (_user is { } user)
        {
            if (Native.XInputGetState(user, out state) == 0) return Buttons(state);
            _user = null;
        }
        // Asking for empty slots is slow, so look for a controller only now and then.
        if (Environment.TickCount64 < _nextScan) return Pad.None;
        _nextScan = Environment.TickCount64 + 2000;
        for (uint i = 0; i < 4; i++)
        {
            if (Native.XInputGetState(i, out state) != 0) continue;
            _user = i;
            return Buttons(state);
        }
        return Pad.None;
    }

    private static Pad Buttons(Native.XInputState s)
    {
        var pad = (Pad)s.Buttons;
        if (s.LeftX < -StickThreshold) pad |= Pad.Left;
        if (s.LeftX > StickThreshold) pad |= Pad.Right;
        return pad;
    }

    public void Dispose() => _timer.Stop();
}
