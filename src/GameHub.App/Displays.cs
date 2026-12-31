using System.Runtime.InteropServices;
using System.Windows;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A monitor. Its places are in pixels of the whole desktop.</summary>
/// <param name="Id">Names the monitor itself, so that it keeps its bars even if Windows numbers it otherwise.</param>
/// <param name="Work">Without the taskbar.</param>
public sealed record Display(string Id, int Number, Int32Rect Bounds, Int32Rect Work, double Scale, bool Primary)
{
    /// <summary>The work area as a window sees it, given how many pixels one of its units has.</summary>
    public Rect Area(double dpi) => Scaled(Work, dpi);
    public Rect Whole(double dpi) => Scaled(Bounds, dpi);
    private static Rect Scaled(Int32Rect r, double by) => new(r.X / by, r.Y / by, r.Width / by, r.Height / by);

    public string Name => Primary ? L.F($"Pantalla {Number} (principal)") : L.F($"Pantalla {Number}");
}

/// <summary>The monitors there are now. Safe on any thread.</summary>
public static class Displays
{
    private static volatile IReadOnlyList<Display>? _all;

    public static IReadOnlyList<Display> All => _all ??= Read();
    public static Display Primary => All.FirstOrDefault(d => d.Primary) ?? All[0];

    /// <summary>One was connected or taken away, or the taskbar moved.</summary>
    public static void Refresh() => _all = null;

    /// <summary>The monitor with that name. While it is not connected its bars wait on the main one, and return with it.</summary>
    public static Display Named(string? id) => id is null ? Primary : All.FirstOrDefault(d => d.Id == id) ?? Primary;

    /// <summary>The one that holds a point, or the nearest.</summary>
    public static Display At(Point p) => All.MinBy(d => Off(p.X, d.Bounds.X, d.Bounds.Width) + Off(p.Y, d.Bounds.Y, d.Bounds.Height))!;

    public static Display Of(Int32Rect area) => At(new Point(area.X + area.Width / 2.0, area.Y + area.Height / 2.0));

    private static double Off(double v, double from, double size) => v < from ? from - v : v >= from + size ? v - from - size + 1 : 0;

    private static List<Display> Read()
    {
        var found = new List<Display>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(monitor, ref info)) return true;
            var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            var id = EnumDisplayDevices(info.Device, 0, ref device, 1) && device.Id.Length > 0 ? device.Id : info.Device;
            var number = int.TryParse(new string([.. info.Device.Where(char.IsDigit)]), out var n) ? n : found.Count + 1;
            var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
            found.Add(new Display(id, number, info.Bounds.Rect, info.Work.Rect, scale, (info.Flags & 1) != 0));
            return true;
        }, 0);
        // Windows may have none for an instant, while it changes them.
        if (found.Count == 0) found.Add(new Display("", 1, new Int32Rect(0, 0, 1920, 1080), new Int32Rect(0, 0, 1920, 1040), 1, true));
        return [.. found.OrderBy(d => !d.Primary).ThenBy(d => d.Number)];
    }

    private struct Box { public int Left, Top, Right, Bottom; public readonly Int32Rect Rect => new(Left, Top, Math.Max(1, Right - Left), Math.Max(1, Bottom - Top)); }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public Box Bounds, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    private delegate bool MonitorProc(nint monitor, nint dc, nint box, nint data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorProc proc, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string device, uint index, ref DisplayDevice found, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
}
