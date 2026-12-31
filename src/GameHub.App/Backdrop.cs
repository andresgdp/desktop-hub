using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace GameHub.App;

/// <summary>What the screen shows behind a bar.</summary>
/// <param name="Mark">The same for two pictures that are the same.</param>
/// <param name="Bright">Average brightness, 0 to 1.</param>
/// <param name="Image">The picture for the glass. Null when nothing has changed since the last one.</param>
public sealed record Scene(ulong Mark, double Bright, BitmapSource? Image);

/// <summary>
/// Looks at the windows behind a bar as Windows' own magnifier does, which can leave some windows out: the bars are not
/// in the picture and still appear in the screenshots and recordings of the user. It works on a thread of its own,
/// which has the hidden window that the magnifier needs.
/// </summary>
public static class Backdrop
{
    private static Dispatcher? _thread;
    private static nint _host, _lens;
    private static (int W, int H) _size;
    private static readonly ImageCallback OnImage = Keep;
    private static byte[] _shot = [];
    private static (int W, int H, int Stride) _got;
    private static bool _broken;

    /// <param name="area">What the picture is of, in pixels; it can go past the ends of the screen.</param>
    /// <param name="pane">The part of it that is needed: the glass and a little more. Around it, its last pixels go on.</param>
    /// <param name="without">Windows to leave out: the bars and whatever is over them.</param>
    /// <param name="last">The mark of the picture before, to know whether anything moved.</param>
    /// <param name="blur">In pixels.</param>
    public static async Task<Scene?> LookAsync(Int32Rect area, Int32Rect pane, nint[] without, ulong last, double blur)
    {
        if (_broken) return null;
        _thread ??= await StartAsync();
        return await _thread.InvokeAsync(() => Look(area, pane, without, last, blur), DispatcherPriority.Normal);
    }

    private static Task<Dispatcher> StartAsync()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() => { ready.SetResult(Dispatcher.CurrentDispatcher); Dispatcher.Run(); }) { IsBackground = true, Name = "Backdrop", Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task;
    }

    private static Scene? Look(Int32Rect area, Int32Rect pane, nint[] without, ulong last, double blur)
    {
        var screen = Displays.Of(pane).Bounds;
        int endX = screen.X + screen.Width, endY = screen.Y + screen.Height;
        int left = Math.Clamp(pane.X, screen.X, endX - 2), top = Math.Clamp(pane.Y, screen.Y, endY - 2);
        int right = Math.Clamp(pane.X + pane.Width, left + 2, endX), bottom = Math.Clamp(pane.Y + pane.Height, top + 2, endY);
        if (!Open(right - left, bottom - top)) { _broken = true; return null; }
        _got = default;
        MagSetWindowFilterList(_lens, 0, without.Length, without);
        if (!MagSetWindowSource(_lens, new Box { Left = left, Top = top, Right = right, Bottom = bottom }) || _got.W == 0) return null;
        var mark = Marked(MemoryMarshal.Cast<byte, ulong>(_shot.AsSpan(0, _got.Stride * _got.H)), HashCode.Combine(area, pane, blur));
        if (mark == last) return new Scene(mark, _bright.GetValueOrDefault(mark), null);

        // Half the size is enough for an edge that is never sharp. Past the ends of the screen, the last pixel goes on.
        int w = Math.Max(1, pane.Width / 2), h = Math.Max(1, pane.Height / 2);
        var small = new byte[w * h * 4];
        var from = new int[w * 2];
        for (var x = 0; x < from.Length; x++) from[x] = Math.Clamp(pane.X + x - left, 0, _got.W - 1) * 4;
        long blue = 0, green = 0, red = 0;
        for (var y = 0; y < h; y++)
        {
            var line = pane.Y + 2 * y - top;
            var row = _shot.AsSpan(Math.Clamp(line, 0, _got.H - 1) * _got.Stride, _got.W * 4);
            var below = _shot.AsSpan(Math.Clamp(line + 1, 0, _got.H - 1) * _got.Stride, _got.W * 4);
            for (int x = 0, to = y * w * 4; x < from.Length; x += 2, to += 4)
            {
                int a = from[x], b = from[x + 1];
                blue += small[to] = (byte)((row[a] + row[b] + below[a] + below[b]) >> 2);
                green += small[to + 1] = (byte)((row[a + 1] + row[b + 1] + below[a + 1] + below[b + 1]) >> 2);
                red += small[to + 2] = (byte)((row[a + 2] + row[b + 2] + below[a + 2] + below[b + 2]) >> 2);
            }
        }
        var bright = (0.0722 * blue + 0.7152 * green + 0.2126 * red) / (255.0 * w * h);
        if (_bright.Count > 40) _bright.Clear();
        _bright[mark] = bright;
        WallShot.Soften(small, w, h, blur / 2);
        int wide = Math.Max(1, area.Width / 2), high = Math.Max(1, area.Height / 2), dx = (pane.X - area.X) / 2, dy = (pane.Y - area.Y) / 2;
        return new Scene(mark, bright, Spread(small, w, h, wide, high, dx, dy));
    }

    /// <summary>What a picture of one area shows of another. Both are in pixels of the screen, and the pictures have half of them.</summary>
    public static BitmapSource Recrop(BitmapSource image, Int32Rect from, Int32Rect to)
    {
        int w = image.PixelWidth, h = image.PixelHeight;
        var pixels = new byte[w * h * 4];
        image.CopyPixels(pixels, w * 4, 0);
        return Spread(pixels, w, h, Math.Max(1, to.Width / 2), Math.Max(1, to.Height / 2), (from.X - to.X) / 2, (from.Y - to.Y) / 2);
    }

    /// <summary>Puts the pixels at that place of a larger picture. Beyond them the last ones go on, since black would darken the glass.</summary>
    private static BitmapSource Spread(byte[] pixels, int w, int h, int wide, int high, int dx, int dy)
    {
        var from = MemoryMarshal.Cast<byte, int>(pixels.AsSpan());
        var whole = new int[wide * high];
        int start = Math.Clamp(dx, 0, wide), end = Math.Clamp(dx + w, start, wide);
        for (var y = 0; y < high; y++)
        {
            var source = from.Slice(Math.Clamp(y - dy, 0, h - 1) * w, w);
            var line = whole.AsSpan(y * wide, wide);
            line[..start].Fill(source[0]);
            if (end > start) source.Slice(start - dx, end - start).CopyTo(line[start..end]);
            line[end..].Fill(source[w - 1]);
        }
        var image = BitmapSource.Create(wide, high, 96, 96, PixelFormats.Bgr32, null, whole, wide * 4);
        image.Freeze();
        return image;
    }

    private static readonly Dictionary<ulong, double> _bright = [];

    private static ulong Marked(ReadOnlySpan<ulong> pixels, int seed)
    {
        var mark = (ulong)seed + 14695981039346656037;
        foreach (var two in pixels) mark = System.Numerics.BitOperations.RotateLeft((mark ^ two) * 0x9E3779B97F4A7C15, 29);
        return mark;
    }

    private static bool Open(int width, int height)
    {
        const uint layered = 0x80000, tool = 0x80, inert = 0x08000000, popup = 0x80000000, child = 0x40000000, visible = 0x10000000;
        if (_lens == 0)
        {
            // The host is never shown: the magnifier hands its picture over without that.
            if (!MagInitialize() || (_host = CreateWindowEx(layered | tool | inert, "Static", "", popup, 0, 0, width, height, 0, 0, 0, 0)) == 0) return false;
            if ((_lens = CreateWindowEx(0, "Magnifier", "", child | visible, 0, 0, width, height, _host, 0, 0, 0)) == 0 || !MagSetImageScalingCallback(_lens, OnImage)) return false;
            _size = (width, height);
        }
        if (_size == (width, height)) return true;
        foreach (var window in new[] { _host, _lens }) Native.SetWindowPos(window, 0, 0, 0, width, height, Native.SWP_NOMOVE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        _size = (width, height);
        return true;
    }

    private static int Keep(nint window, nint pixels, Header header, nint to, Header toHeader, Box unclipped, Box clipped, nint dirty)
    {
        var length = (int)(header.Stride * header.Height);
        if (_shot.Length < length) _shot = new byte[length];
        Marshal.Copy(pixels + (nint)header.Offset, _shot, 0, length);
        _got = ((int)header.Width, (int)header.Height, (int)header.Stride);
        return 1;
    }

    [StructLayout(LayoutKind.Sequential)] private struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct Header { public uint Width, Height; public Guid Format; public uint Stride, Offset; public nuint Size; }
    private delegate int ImageCallback(nint window, nint pixels, Header header, nint to, Header toHeader, Box unclipped, Box clipped, nint dirty);
    [DllImport("magnification.dll")] private static extern bool MagInitialize();
    [DllImport("magnification.dll")] private static extern bool MagSetWindowSource(nint window, Box source);
    [DllImport("magnification.dll")] private static extern bool MagSetWindowFilterList(nint window, uint mode, int count, nint[] windows);
    [DllImport("magnification.dll")] private static extern bool MagSetImageScalingCallback(nint window, ImageCallback callback);
    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)] private static extern nint CreateWindowEx(uint extended, string kind, string name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint data);
}
