using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace GameHub.App;

internal static class Native
{
    public const int WM_WINDOWPOSCHANGING = 0x0046, WM_HOTKEY = 0x0312, WM_MOUSEACTIVATE = 0x0021,
        WM_DISPLAYCHANGE = 0x007E, WM_SETTINGCHANGE = 0x001A, WM_MOUSEHWHEEL = 0x020E;
    public const int MA_NOACTIVATE = 3;
    public const int GWL_EXSTYLE = -20, GWLP_HWNDPARENT = -8;
    public const long WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20;
    public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
    public const uint MOD_NOREPEAT = 0x4000;
    public static readonly nint HWND_BOTTOM = 1, HWND_TOPMOST = -1;

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS { public nint hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    [StructLayout(LayoutKind.Sequential)]
    public struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    public delegate void WinEventProc(nint hook, uint ev, nint hwnd, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLongPtr(nint h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetWindowLongPtr(nint h, int i, nint v);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32.dll")] public static extern nint GetTopWindow(nint h);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint h, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint FindWindowEx(nint parent, nint after, string? cls, string? title);
    [DllImport("user32.dll")] public static extern nint SetWinEventHook(uint min, uint max, nint mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, out nint icon, out uint id, uint count, uint flags);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(nint icon);
    [DllImport("xinput1_4.dll")] public static extern uint XInputGetState(uint user, out XInputState state);

    [DllImport("user32.dll")] private static extern nint GetDC(nint h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(nint dc, int index);

    public static int RefreshRate()
    {
        const int verticalRefresh = 116;
        var dc = GetDC(0);
        var rate = GetDeviceCaps(dc, verticalRefresh);
        ReleaseDC(0, dc);
        return Math.Clamp(rate, 60, 240);
    }

    [DllImport("gdi32.dll")] private static extern uint GetPixel(nint dc, int x, int y);

    /// <summary>What the screen shows under the pointer.</summary>
    public static System.Windows.Media.Color ColorAtCursor()
    {
        if (!GetCursorPos(out var at)) return default;
        var dc = GetDC(0);
        var c = GetPixel(dc, at.X, at.Y);
        ReleaseDC(0, dc);
        return System.Windows.Media.Color.FromRgb((byte)c, (byte)(c >> 8), (byte)(c >> 16));
    }

    /// <summary>The monitor that another program fills, as a game or a film does.</summary>
    public static Display? FullScreen()
    {
        const long caption = 0xC00000;
        var window = GetForegroundWindow();
        if (window == 0 || !GetWindowRect(window, out var r)) return null;
        var display = Displays.Of(new Int32Rect(r.Left, r.Top, Math.Max(0, r.Right - r.Left), Math.Max(0, r.Bottom - r.Top)));
        var all = display.Bounds;
        if (r.Left > all.X || r.Top > all.Y || r.Right < all.X + all.Width || r.Bottom < all.Y + all.Height) return null;
        GetWindowThreadProcessId(window, out var process);
        if (process == Environment.ProcessId || (GetWindowLongPtr(window, -16) & caption) == caption) return null;
        var name = new StringBuilder(64);
        GetClassName(window, name, name.Capacity);
        return name.ToString() is "Progman" or "WorkerW" ? null : display;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int size);

    private struct Point2 { public int X, Y; }
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point2 point);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point2 point);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int process);

    /// <summary>The pointer in pixels of the screen, also during a drag, when WPF does not follow it.</summary>
    public static Point Cursor() => GetCursorPos(out var at) ? new Point(at.X, at.Y) : new Point(double.NegativeInfinity, 0);

    public static bool EscapePressed() => (GetAsyncKeyState(0x1B) & 0x8000) != 0;

    /// <summary>True when a mouse button is, or has just been, pressed over a window of another program.</summary>
    public static bool PressedElsewhere()
    {
        if (((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8001) == 0 || !GetCursorPos(out var at)) return false;
        GetWindowThreadProcessId(WindowFromPoint(at), out var process);
        return process != Environment.ProcessId;
    }

    private struct Box { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Box box);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

    /// <summary>True when, under <paramref name="hwnd"/>, some window lies between that area of the screen and the desktop.</summary>
    public static bool CoversWindows(nint hwnd, Int32Rect area)
    {
        const uint next = 2;
        const int cloaked = 14;
        const long clickThrough = 0x20;
        for (var h = GetWindow(hwnd, next); h != 0; h = GetWindow(h, next))
        {
            if (!IsWindowVisible(h) || IsIconic(h)) continue;
            if (FindWindowEx(h, 0, "SHELLDLL_DefView", null) != 0) return false;
            if (!GetWindowRect(h, out var r) || r.Left >= area.X + area.Width || r.Right <= area.X || r.Top >= area.Y + area.Height || r.Bottom <= area.Y) continue;
            if ((GetWindowLongPtr(h, GWL_EXSTYLE) & clickThrough) != 0) continue;
            if (DwmGetWindowAttribute(h, cloaked, out var hidden, 4) == 0 && hidden != 0) continue;
            GetWindowThreadProcessId(h, out var process);
            // The bars themselves are glass; the library and the dialogs are not worth looking through either.
            if (process == Environment.ProcessId && Desk.Current?.IsDock(h) == true) continue;
            return true;
        }
        return false;
    }

    /// <summary>What is seen over <paramref name="hwnd"/> in that area of the screen: menus, notices, other bars.</summary>
    public static IEnumerable<nint> Above(nint hwnd, Int32Rect area)
    {
        const uint previous = 3;
        for (var h = GetWindow(hwnd, previous); h != 0; h = GetWindow(h, previous))
            if (IsWindowVisible(h) && GetWindowRect(h, out var r) && r.Left < area.X + area.Width && r.Right > area.X && r.Top < area.Y + area.Height && r.Bottom > area.Y) yield return h;
    }

    /// <summary>True when a single window of another program covers all of that area of the screen.</summary>
    public static bool Hidden(nint hwnd, Int32Rect area)
    {
        const uint previous = 3;
        const int cloaked = 14;
        const long layered = 0x80000; // It may be see-through.
        for (var h = GetWindow(hwnd, previous); h != 0; h = GetWindow(h, previous))
        {
            if (!IsWindowVisible(h) || IsIconic(h) || (GetWindowLongPtr(h, GWL_EXSTYLE) & layered) != 0) continue;
            if (!GetWindowRect(h, out var r) || r.Left > area.X || r.Top > area.Y || r.Right < area.X + area.Width || r.Bottom < area.Y + area.Height) continue;
            if (DwmGetWindowAttribute(h, cloaked, out var hidden, 4) == 0 && hidden != 0) continue;
            return true;
        }
        return false;
    }

    /// <summary>True when a window of another program lies over any of that area of the screen.</summary>
    public static bool Covered(nint hwnd, Int32Rect area)
    {
        const int cloaked = 14;
        foreach (var h in Above(hwnd, area))
        {
            if (IsIconic(h) || (GetWindowLongPtr(h, GWL_EXSTYLE) & WS_EX_TRANSPARENT) != 0) continue;
            if (DwmGetWindowAttribute(h, cloaked, out var hidden, 4) == 0 && hidden != 0) continue;
            GetWindowThreadProcessId(h, out var process);
            if (process != Environment.ProcessId) return true;
        }
        return false;
    }

    public static bool ButtonDown() => ((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8000) != 0;

    public static bool IsTopmost(nint hwnd) => (GetWindowLongPtr(hwnd, GWL_EXSTYLE) & 8) != 0;

    /// <summary>True when the window that holds the desktop icons is in front of <paramref name="hwnd"/>.</summary>
    public static bool DesktopCovers(nint hwnd)
    {
        const uint next = 2;
        for (var h = GetTopWindow(0); h != 0; h = GetWindow(h, next))
        {
            if (h == hwnd) return false;
            if (FindWindowEx(h, 0, "SHELLDLL_DefView", null) != 0) return true;
        }
        return false;
    }
}
