using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A still of the part of the wallpaper behind a window, plus what the whole picture looks like.</summary>
public sealed class WallShot
{
    private readonly byte[] _crop;
    private readonly int _width, _height;
    private readonly byte[] _small; // 64 x 36 BGR, the whole screen

    internal WallShot(byte[] crop, int width, int height, byte[] small, bool live, Int32Rect screen)
    {
        (_crop, _width, _height, _small, Live, Screen) = (crop, width, height, small, live, screen);
        Read();
    }

    /// <summary>False when the picture came from a plain file or colour because no animated wallpaper was running.</summary>
    public bool Live { get; }
    /// <summary>The monitor it is of, in pixels of the desktop.</summary>
    public Int32Rect Screen { get; }
    /// <summary>Centre of the brightest part, as a fraction of the screen.</summary>
    public Point Light { get; private set; }
    public Color LightColor { get; private set; }
    public Color Tone { get; private set; }

    private double Bright(int i) => (0.0722 * _small[i] + 0.7152 * _small[i + 1] + 0.2126 * _small[i + 2]) / 255;

    private void Read()
    {
        double max = 0, weight = 0, x = 0, y = 0, toneWeight = 0;
        double[] light = new double[3], tone = new double[3];
        for (var i = 0; i < _small.Length; i += 3) max = Math.Max(max, Bright(i));
        for (var i = 0; i < _small.Length; i += 3)
        {
            var n = i / 3;
            var v = Bright(i);
            if (v >= max * 0.7)
            {
                weight += v; x += v * (n % 64); y += v * (n / 64);
                for (var k = 0; k < 3; k++) light[k] += _small[i + k] * v;
            }
            var vivid = Math.Max(_small[i], Math.Max(_small[i + 1], _small[i + 2])) - Math.Min(_small[i], Math.Min(_small[i + 1], _small[i + 2])) + 4.0;
            toneWeight += vivid;
            for (var k = 0; k < 3; k++) tone[k] += _small[i + k] * vivid;
        }
        Light = weight > 0 ? new Point(x / weight / 64, y / weight / 36) : new Point(0.5, 0);
        var top = Math.Max(1e-6, light.Max());
        // Half way to white: a hint of the colour of the light, never a coloured outline.
        byte L(int k) => (byte)(255 * (0.45 * light[k] / top + 0.55));
        LightColor = Color.FromRgb(L(2), L(1), L(0));
        Tone = Color.FromRgb((byte)(tone[2] / toneWeight), (byte)(tone[1] / toneWeight), (byte)(tone[0] / toneWeight));
    }

    /// <summary>Average difference between two pictures of the whole screen, 0 to 255.</summary>
    public double Distance(WallShot other)
    {
        long sum = 0;
        for (var i = 0; i < _small.Length; i++) sum += Math.Abs(_small[i] - other._small[i]);
        return (double)sum / _small.Length;
    }

    /// <summary>Average difference, 0 to 255, in an area given as fractions of the screen.</summary>
    public double Distance(WallShot other, Rect area)
    {
        double sum = 0;
        var count = 0;
        for (var y = Math.Clamp((int)(area.Top * 36), 0, 35); y <= Math.Clamp((int)(area.Bottom * 36), 0, 35); y++)
            for (var x = Math.Clamp((int)(area.Left * 64), 0, 63); x <= Math.Clamp((int)(area.Right * 64), 0, 63); x++, count++)
                for (var k = 0; k < 3; k++) sum += Math.Abs(_small[(y * 64 + x) * 3 + k] - other._small[(y * 64 + x) * 3 + k]) / 3.0;
        return count == 0 ? 0 : sum / count;
    }

    /// <summary>Average brightness, 0 to 1, of an area given as fractions of the screen.</summary>
    public double Behind(Rect area)
    {
        double sum = 0;
        var count = 0;
        for (var y = Math.Clamp((int)(area.Top * 36), 0, 35); y <= Math.Clamp((int)(area.Bottom * 36), 0, 35); y++)
            for (var x = Math.Clamp((int)(area.Left * 64), 0, 63); x <= Math.Clamp((int)(area.Right * 64), 0, 63); x++, count++)
                sum += Bright((y * 64 + x) * 3);
        return count == 0 ? 0 : sum / count;
    }

    public BitmapSource Small()
    {
        var image = BitmapSource.Create(64, 36, 96, 96, PixelFormats.Bgr24, null, _small, 64 * 3);
        image.Freeze();
        return image;
    }

    /// <summary>The crop behind the window, blurred. A strong blur works on a smaller copy: nobody can tell.</summary>
    /// <param name="least">Shrinks it at least so many times.</param>
    public BitmapSource Blurred(double radius, int least = 1)
    {
        var shrink = Math.Max(least, radius >= 12 ? 4 : radius >= 5 ? 2 : 1);
        int w = Math.Max(1, _width / shrink), h = Math.Max(1, _height / shrink);
        var data = shrink == 1 ? (byte[])_crop.Clone() : Shrink(_crop, _width, w, h, shrink);
        Soften(data, w, h, radius / shrink);
        var image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, data, w * 4);
        image.Freeze();
        return image;
    }

    /// <summary>Blurs these pixels where they are.</summary>
    public static void Soften(byte[] data, int w, int h, double radius)
    {
        var r = (int)Math.Round(radius * 0.6);
        if (r > 0)
        {
            var other = new byte[data.Length];
            // One wider pass spreads as much as three of a single pixel, in a third of the time.
            var passes = r == 1 ? 1 : 3;
            if (r == 1) r = 2;
            for (var pass = 0; pass < passes; pass++)
            {
                Box(data, other, w, h, r, 4, w * 4);
                Box(other, data, h, w, r, w * 4, 4);
            }
        }
    }

    private static byte[] Shrink(byte[] source, int width, int w, int h, int by)
    {
        var result = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                for (var k = 0; k < 3; k++)
                {
                    var sum = 0;
                    for (var j = 0; j < by; j++)
                        for (var i = 0; i < by; i++) sum += source[((y * by + j) * width + x * by + i) * 4 + k];
                    result[(y * w + x) * 4 + k] = (byte)(sum / (by * by));
                }
        return result;
    }

    private static void Box(byte[] from, byte[] to, int length, int lines, int r, int step, int lineStep) =>
        Parallel.For(0, lines, line =>
        {
            var start = line * lineStep;
            for (var k = 0; k < 3; k++)
            {
                var sum = 0;
                for (var i = -r; i <= r; i++) sum += from[start + Math.Clamp(i, 0, length - 1) * step + k];
                for (var i = 0; i < length; i++)
                {
                    to[start + i * step + k] = (byte)(sum / (2 * r + 1));
                    sum += from[start + Math.Min(i + r + 1, length - 1) * step + k] - from[start + Math.Max(i - r, 0) * step + k];
                }
            }
        });
}

/// <summary>The whole wallpaper at hand, for a pane of glass that moves over it.</summary>
public sealed class WallSheet
{
    private readonly byte[] _pixels;
    private readonly int _width, _height;
    private readonly double _scale;

    /// <summary>The monitor it is of.</summary>
    public Int32Rect Screen { get; }

    private WallSheet(BitmapSource image, Int32Rect screen)
    {
        (_width, _height, _scale, Screen) = (image.PixelWidth, image.PixelHeight, (double)image.PixelWidth / screen.Width, screen);
        _pixels = new byte[_width * _height * 4];
        image.CopyPixels(_pixels, _width * 4, 0);
    }

    /// <param name="engine">Window of the animated wallpaper; 0 takes a softened still instead.</param>
    public static Task<WallSheet?> TakeAsync(nint engine, Int32Rect screen, double blur) => Task.Run(() =>
    {
        var image = engine != 0 ? Wallpaper.Follow(engine, screen, [screen])?[0] : Wallpaper.Take(screen).Blurred(Math.Max(2, blur), 2);
        return image is null ? null : new WallSheet(image, screen);
    });

    /// <summary>What lies behind an area of the screen, in its pixels. Past the ends of the screen, the last pixel goes on.</summary>
    public BitmapSource Behind(Int32Rect area)
    {
        int w = Math.Max(1, (int)(area.Width * _scale)), h = Math.Max(1, (int)(area.Height * _scale)), left = (int)Math.Round((area.X - Screen.X) * _scale), top = (int)Math.Round((area.Y - Screen.Y) * _scale);
        var part = new byte[w * h * 4];
        int from = Math.Clamp(-left, 0, w), to = Math.Clamp(_width - left, from, w);
        for (var y = 0; y < h; y++)
        {
            int row = Math.Clamp(top + y, 0, _height - 1) * _width * 4, line = y * w * 4;
            if (to > from) Buffer.BlockCopy(_pixels, row + (left + from) * 4, part, line + from * 4, (to - from) * 4);
            for (var x = 0; x < from; x++) Buffer.BlockCopy(_pixels, row, part, line + x * 4, 4);
            for (var x = to; x < w; x++) Buffer.BlockCopy(_pixels, row + (_width - 1) * 4, part, line + x * 4, 4);
        }
        var image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, part, w * 4);
        image.Freeze();
        return image;
    }
}

/// <summary>Takes stills of the wallpaper, whether Wallpaper Engine draws it or Windows does. Never of the windows above it.</summary>
public static class Wallpaper
{
    /// <summary>Area in pixels of the desktop; it may reach outside of the monitor that holds its middle, which is the one looked at. Safe on any thread.</summary>
    public static WallShot Take(Int32Rect area)
    {
        var screen = Displays.Of(area).Bounds;
        int width = screen.Width, height = screen.Height;
        var live = FindEngine(screen, out var place);
        var pixels = live != 0 ? Print(live, place.Width, place.Height) : null;
        var fromEngine = pixels is not null;
        // One window of the engine may draw on several monitors.
        var (stride, start) = fromEngine ? (place.Width, (screen.Y - place.Y) * place.Width + screen.X - place.X) : (width, 0);
        pixels ??= FromFile(screen) ?? Plain(width, height);

        int w = Math.Max(1, area.Width), h = Math.Max(1, area.Height);
        var crop = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
        {
            var row = start + Mirror(area.Y - screen.Y + y, height) * stride;
            for (var x = 0; x < w; x++)
            {
                var from = (row + Mirror(area.X - screen.X + x, width)) * 4;
                var to = (y * w + x) * 4;
                crop[to] = pixels[from]; crop[to + 1] = pixels[from + 1]; crop[to + 2] = pixels[from + 2];
            }
        }

        var small = new byte[64 * 36 * 3];
        for (var y = 0; y < 36; y++)
            for (var x = 0; x < 64; x++)
                for (var k = 0; k < 3; k++)
                {
                    int sum = 0, count = 0;
                    for (var j = y * height / 36; j < (y + 1) * height / 36; j += 4)
                        for (var i = x * width / 64; i < (x + 1) * width / 64; i += 4, count++) sum += pixels[(start + j * stride + i) * 4 + k];
                    small[(y * 64 + x) * 3 + k] = (byte)(sum / Math.Max(1, count));
                }
        if (fromEngine) System.Buffers.ArrayPool<byte>.Shared.Return(pixels);
        return new WallShot(crop, w, h, small, fromEngine, screen);
    }

    private static int Mirror(int v, int size)
    {
        if (v < 0) v = -v - 1;
        if (v >= size) v = 2 * size - 1 - v;
        return Math.Clamp(v, 0, size - 1);
    }

    /// <summary>True for the windows in which Wallpaper Engine draws.</summary>
    public static bool IsEngine(nint window)
    {
        var name = new System.Text.StringBuilder(64);
        return GetClassName(window, name, name.Capacity) > 3 && name.ToString().StartsWith("WPE", StringComparison.Ordinal);
    }

    /// <summary>The window of the engine on the main monitor. It changes when another wallpaper takes the place of the current one.</summary>
    public static nint Source() => Source(Displays.Primary.Bounds);
    public static nint Source(Int32Rect screen) => FindEngine(screen, out _);
    /// <summary>On whichever monitor it draws, the main one first.</summary>
    public static nint AnySource() => Displays.All.Select(d => Source(d.Bounds)).FirstOrDefault(w => w != 0);

    private static nint FindEngine(Int32Rect screen, out Int32Rect place)
    {
        nint found = 0;
        var at = new Box();
        var name = new System.Text.StringBuilder(64);
        EnumWindows((top, _) =>
        {
            // Scenes, videos and web pages are drawn by windows of different classes; all of them start alike.
            for (nint child = 0; (child = Native.FindWindowEx(top, child, null, null)) != 0;)
                if (GetClassName(child, name.Clear(), name.Capacity) > 3 && name.ToString().StartsWith("WPE", StringComparison.Ordinal) && IsWindowVisible(child)
                    && GetWindowRect(child, out var r) && r.Left <= screen.X && r.Top <= screen.Y && r.Right >= screen.X + screen.Width && r.Bottom >= screen.Y + screen.Height) (found, at) = (child, r);
            return found == 0;
        }, 0);
        place = new Int32Rect(at.Left, at.Top, at.Right - at.Left, at.Bottom - at.Top);
        return found;
    }

    /// <summary>The picture is in a rented array, which may be longer: an open bar asks for one every second.</summary>
    private static byte[]? Print(nint window, int width, int height)
    {
        var screen = GetDC(0);
        var dc = CreateCompatibleDC(screen);
        var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
        var bitmap = CreateDIBSection(dc, ref info, 0, out var bits, 0, 0);
        var old = SelectObject(dc, bitmap);
        try
        {
            if (bitmap == 0 || !PrintWindow(window, dc, 2)) return null;
            GdiFlush();
            var size = width * height * 4;
            var pixels = System.Buffers.ArrayPool<byte>.Shared.Rent(size);
            Marshal.Copy(bits, pixels, 0, size);
            // A wallpaper that has not drawn yet gives an empty picture.
            for (var i = 0; i < size; i += 4 * 97) if ((pixels[i] | pixels[i + 1] | pixels[i + 2]) != 0) return pixels;
            System.Buffers.ArrayPool<byte>.Shared.Return(pixels);
            return null;
        }
        finally
        {
            SelectObject(dc, old);
            DeleteObject(bitmap);
            DeleteDC(dc);
            ReleaseDC(0, screen);
        }
    }

    private static nint _liveDc, _liveBitmap, _liveBits;
    private static (int W, int H) _liveSize;

    /// <summary>
    /// The live picture behind several windows at once, at half size: enough for what the bent edge shows, which is
    /// never sharp. One picture serves for all of them. Null without an animated wallpaper.
    /// </summary>
    /// <param name="screen">The monitor where those windows are.</param>
    public static BitmapSource[]? Follow(nint engine, Int32Rect screen, IReadOnlyList<Int32Rect> areas)
    {
        lock (Gate) return Look(engine, screen, areas);
    }

    private static readonly object Gate = new();

    private static BitmapSource[]? Look(nint engine, Int32Rect screen, IReadOnlyList<Int32Rect> areas)
    {
        if (!GetWindowRect(engine, out var at)) return null;
        int width = at.Right - at.Left, height = at.Bottom - at.Top;
        // It has just moved to another monitor.
        if (at.Left > screen.X || at.Top > screen.Y || at.Right < screen.X + screen.Width || at.Bottom < screen.Y + screen.Height) return null;
        if (_liveSize != (width, height))
        {
            if (_liveDc != 0) { DeleteDC(_liveDc); DeleteObject(_liveBitmap); }
            var dc = GetDC(0);
            _liveDc = CreateCompatibleDC(dc);
            ReleaseDC(0, dc);
            var info = new BitmapInfo { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
            _liveBitmap = CreateDIBSection(_liveDc, ref info, 0, out _liveBits, 0, 0);
            SelectObject(_liveDc, _liveBitmap);
            _liveSize = _liveBitmap == 0 ? default : (width, height);
        }
        if (_liveBitmap == 0 || !PrintWindow(engine, _liveDc, 2)) return null;
        GdiFlush();
        var line = new byte[width * 4];
        var result = new BitmapSource[areas.Count];
        for (var n = 0; n < areas.Count; n++)
        {
            var area = areas[n];
            int w = Math.Max(1, area.Width / 2), h = Math.Max(1, area.Height / 2);
            var from = new int[w * 2];
            for (var x = 0; x < from.Length; x++) from[x] = (Mirror(area.X - screen.X + x, screen.Width) + screen.X - at.Left) * 4;
            var sums = new int[w * 3];
            var small = new byte[w * h * 4];
            for (var y = 0; y < h; y++)
            {
                Array.Clear(sums);
                for (var half = 0; half < 2; half++)
                {
                    Marshal.Copy(_liveBits + (nint)(Mirror(area.Y - screen.Y + 2 * y + half, screen.Height) + screen.Y - at.Top) * width * 4, line, 0, line.Length);
                    for (int x = 0, s = 0; x < from.Length; x += 2, s += 3)
                    {
                        int a = from[x], b = from[x + 1];
                        sums[s] += line[a] + line[b];
                        sums[s + 1] += line[a + 1] + line[b + 1];
                        sums[s + 2] += line[a + 2] + line[b + 2];
                    }
                }
                for (int x = 0, s = 0, to = y * w * 4; x < w; x++, s += 3, to += 4)
                    (small[to], small[to + 1], small[to + 2]) = ((byte)(sums[s] >> 2), (byte)(sums[s + 1] >> 2), (byte)(sums[s + 2] >> 2));
            }
            result[n] = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, small, w * 4);
            result[n].Freeze();
        }
        return result;
    }

    /// <summary>The picture Windows has on a monitor, when each can have its own, and whether one is spread over all of them.</summary>
    internal static (string? File, bool Spread) FileOf(Int32Rect screen)
    {
        IDesktopWallpaper? desktop = null;
        try
        {
            desktop = (IDesktopWallpaper)new DesktopWallpaper();
            var spread = desktop.GetPosition() == 5;
            for (uint i = 0, count = desktop.GetMonitorDevicePathCount(); i < count; i++)
            {
                var id = desktop.GetMonitorDevicePathAt(i);
                // Those no longer connected have no place.
                if (desktop.GetMonitorRECT(id, out var r) == 0 && r.Left == screen.X && r.Top == screen.Y) return (desktop.GetWallpaper(id), spread);
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException or ArgumentException) { }
        finally { if (desktop is not null) Marshal.ReleaseComObject(desktop); }
        return default;
    }

    private static byte[]? FromFile(Int32Rect screen)
    {
        var (own, spread) = Displays.All.Count > 1 ? FileOf(screen) : default;
        var path = new System.Text.StringBuilder(1024);
        if (string.IsNullOrEmpty(own) && (!SystemParametersInfo(0x73, path.Capacity, path, 0) || path.Length == 0)) return null;
        // Spread over all of them, each shows its part.
        var whole = screen;
        if (spread) foreach (var other in Displays.All) whole = Union(whole, other.Bounds);
        int width = whole.Width, height = whole.Height;
        try
        {
            using var file = System.IO.File.OpenRead(string.IsNullOrEmpty(own) ? path.ToString() : own);
            var image = BitmapFrame.Create(file, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var scale = Math.Max((double)width / image.PixelWidth, (double)height / image.PixelHeight);
            var scaled = new FormatConvertedBitmap(new TransformedBitmap(image, new ScaleTransform(scale, scale)), PixelFormats.Bgr32, null, 0);
            int w = Math.Min(width, scaled.PixelWidth), h = Math.Min(height, scaled.PixelHeight);
            var pixels = new byte[width * height * 4];
            scaled.CopyPixels(new Int32Rect((scaled.PixelWidth - w) / 2, (scaled.PixelHeight - h) / 2, w, h), pixels, width * 4, 0);
            if (!spread) return pixels;
            var part = new byte[screen.Width * screen.Height * 4];
            for (var y = 0; y < screen.Height; y++) Buffer.BlockCopy(pixels, ((screen.Y - whole.Y + y) * width + screen.X - whole.X) * 4, part, y * screen.Width * 4, screen.Width * 4);
            return part;
        }
        catch (Exception e) when (e is System.IO.IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or System.IO.FileFormatException or OverflowException)
        {
            return null;
        }
    }

    private static Int32Rect Union(Int32Rect a, Int32Rect b)
    {
        int x = Math.Min(a.X, b.X), y = Math.Min(a.Y, b.Y);
        return new Int32Rect(x, y, Math.Max(a.X + a.Width, b.X + b.Width) - x, Math.Max(a.Y + a.Height, b.Y + b.Height) - y);
    }

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] private class DesktopWallpaper;

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out Box box);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }

    private static byte[] Plain(int width, int height)
    {
        var color = GetSysColor(1);
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2]) = ((byte)(color >> 16), (byte)(color >> 8), (byte)color);
        return pixels;
    }

    private struct BitmapInfo { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Colors; }
    private struct Box { public int Left, Top, Right, Bottom; }
    private delegate bool EnumProc(nint window, nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, nint data);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Box box);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern int GetSysColor(int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SystemParametersInfo(int action, int size, System.Text.StringBuilder text, int flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
