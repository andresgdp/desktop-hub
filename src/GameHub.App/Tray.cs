using System.Runtime.InteropServices;

namespace GameHub.App;

/// <summary>The icon beside the clock of Windows: the way in when windows cover every bar.</summary>
internal sealed class Tray : IDisposable
{
    /// <summary>What Windows sends to the window when the icon is used.</summary>
    public const int Message = 0x8000 + 1;
    private const int Click = 0x202, RightClick = 0x205;
    /// <summary>The taskbar has started again, and forgot its icons.</summary>
    private static readonly int Restarted = (int)RegisterWindowMessage("TaskbarCreated");
    private readonly Action _open, _menu;
    private readonly nint _icon;
    private Data _data;

    public Tray(nint window, Action open, Action menu)
    {
        (_open, _menu) = (open, menu);
        var side = GetSystemMetrics(49); // That of small icons.
        if (Environment.ProcessPath is { } program) Native.PrivateExtractIcons(program, 0, side, side, out _icon, out _, 1, 0);
        _data = new Data { Size = Marshal.SizeOf<Data>(), Window = window, Id = 1, Flags = 1 | 2 | 4, Callback = Message, Icon = _icon != 0 ? _icon : LoadIcon(0, 32512), Tip = "Desklean", Info = "", Title = "" };
        Shell_NotifyIcon(0, ref _data);
    }

    /// <summary>True when the message was for the icon.</summary>
    public bool Hear(int message, nint lParam)
    {
        if (message == Restarted) { Shell_NotifyIcon(0, ref _data); return false; }
        if (message != Message) return false;
        if ((int)lParam == Click) _open();
        else if ((int)lParam == RightClick) _menu();
        return true;
    }

    public void Dispose()
    {
        Shell_NotifyIcon(2, ref _data);
        if (_icon != 0) Native.DestroyIcon(_icon);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Data
    {
        public int Size;
        public nint Window;
        public int Id, Flags, Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public int InfoFlags;
        public Guid Item;
        public nint Balloon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(int what, ref Data data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern nint LoadIcon(nint module, nint name);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
}
