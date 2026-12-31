using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace GameHub.App;

/// <summary>
/// Hides the instant in which a see-through window changes size and place. Windows moves its former picture at
/// once, and WPF brings the new one some frames later: meanwhile the glass would show somewhere else. So a copy of
/// what the screen shows stands in front, and the window is not shown until it has drawn itself again.
/// </summary>
internal sealed class Cover
{
    private readonly nint _window, _copy, _bitmap;
    private int _frames;

    /// <summary>How many there have been, to know whether one came up while the screen was being looked at.</summary>
    public static int Count { get; private set; }
    /// <summary>The copies in view. The bar may be raised over its own, which then would be seen through the glass.</summary>
    public static HashSet<nint> Copies { get; } = [];

    private Cover(nint window, nint copy, nint bitmap) => (_window, _copy, _bitmap) = (window, copy, bitmap);

    /// <param name="area">What the window shows, in pixels of the screen.</param>
    public static void During(nint window, Int32Rect area, Action move)
    {
        var cover = area.Width > 0 && area.Height > 0 ? Over(window, area) : null;
        try { move(); }
        finally { if (cover is not null) CompositionTarget.Rendering += cover.Wait; }
    }

    private static Cover? Over(nint window, Int32Rect a)
    {
        const int copyBits = 0x00CC0020, bitmapStyle = 0xE, popup = unchecked((int)0x80000000), setImage = 0x172;
        const uint show = 0x40;
        var screen = GetDC(0);
        var dc = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, a.Width, a.Height);
        var old = SelectObject(dc, bitmap);
        BitBlt(dc, 0, 0, a.Width, a.Height, screen, a.X, a.Y, copyBits);
        SelectObject(dc, old);
        DeleteDC(dc);
        ReleaseDC(0, screen);
        var copy = CreateWindowEx((int)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE), "STATIC", null, popup | bitmapStyle, a.X, a.Y, a.Width, a.Height, 0, 0, 0, 0);
        if (copy == 0) { DeleteObject(bitmap); return null; }
        Count++;
        Copies.Add(copy);
        SendMessage(copy, setImage, 0, bitmap);
        Native.SetWindowPos(copy, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | show);
        UpdateWindow(copy);
        DwmFlush();
        Cloak(window, true);
        return new Cover(window, copy, bitmap);
    }

    private void Wait(object? sender, EventArgs e)
    {
        // The drawing thread needs a couple of frames after the layout.
        if (++_frames < 4) return;
        CompositionTarget.Rendering -= Wait;
        DwmFlush();
        Cloak(_window, false);
        DwmFlush();
        DestroyWindow(_copy);
        Copies.Remove(_copy);
        DeleteObject(_bitmap);
    }

    private static void Cloak(nint window, bool yes)
    {
        var value = yes ? 1 : 0;
        DwmSetWindowAttribute(window, 13, ref value, 4);
    }

    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(int extended, string type, string? title, int style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint data);
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool UpdateWindow(nint window);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, int how);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
}
