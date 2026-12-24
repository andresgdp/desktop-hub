using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameHub.Core;
using Windows.Data.Pdf;
using Windows.Storage;
using Windows.Storage.Streams;

namespace GameHub.App;

/// <summary>Icons and first pages for files. Pages are drawn once and kept in the data folder.</summary>
public static class Pictures
{
    private static readonly SemaphoreSlim PdfGate = new(1);
    private static readonly BlockingCollection<Action> Shell = [];
    private static readonly string Pages = Path.Combine(HubStore.DefaultFolder, "pages");

    static Pictures()
    {
        // Some icon handlers only work on a single-threaded apartment.
        var thread = new Thread(() => { foreach (var job in Shell.GetConsumingEnumerable()) job(); }) { IsBackground = true, Name = "Icons" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    public static async Task<BitmapSource?> ForAsync(HubItem item, int width)
    {
        if (item.CustomIcon is { } custom && await Images.LoadAsync(custom, width) is { } own) return own;
        if (item.Missing) return null;
        var type = Path.GetExtension(item.Path).ToLowerInvariant();
        if (item.Look == ItemLook.Page)
        {
            if (type is ".jpg" or ".jpeg" or ".png") return await Images.LoadAsync(item.Path, width);
            if (type == ".pdf" && await PageAsync(item, width) is { } page) return page;
        }
        // Asking the shell takes long enough to be noticed, so each icon is asked for once.
        var kept = CacheFile(item, "icon");
        if (File.Exists(kept)) return await Images.LoadAsync(kept, 128);
        if (await IconAsync(item.Path) is not { } icon) return null;
        await Task.Run(() => Keep(icon, kept));
        return icon;
    }

    private static string CacheFile(HubItem item, string kind) =>
        Path.Combine(Pages, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}|{item.Id}|{item.Modified.Ticks}")))[..32] + ".png");

    private static void Keep(BitmapSource image, string target)
    {
        try
        {
            Directory.CreateDirectory(Pages);
            var temp = target + "." + Guid.NewGuid().ToString("N");
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
            using (var output = File.Create(temp)) encoder.Save(output);
            File.Move(temp, target, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>True when the picture is the sheet itself and not an icon to put on one.</summary>
    public static bool IsSheet(HubItem item, BitmapSource image) => item.Look == ItemLook.Page && item.CustomIcon is null
        && (image.PixelWidth != image.PixelHeight || Path.GetExtension(item.Path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".pdf");

    private static async Task<BitmapSource?> PageAsync(HubItem item, int width)
    {
        var file = CacheFile(item, "page");
        if (!File.Exists(file))
        {
            await PdfGate.WaitAsync();
            try { if (!File.Exists(file)) await Task.Run(() => DrawPageAsync(item.Path, file)); }
            catch (Exception) { return null; } // Damaged or protected files keep their icon.
            finally { PdfGate.Release(); }
        }
        return await Images.LoadAsync(file, width);
    }

    private static async Task DrawPageAsync(string source, string target)
    {
        var pdf = await PdfDocument.LoadFromFileAsync(await StorageFile.GetFileFromPathAsync(source));
        using var page = pdf.GetPage(0);
        using var stream = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(stream, new PdfPageRenderOptions { DestinationWidth = 320 });
        Directory.CreateDirectory(Pages);
        var temp = target + ".tmp";
        using (var output = File.Create(temp)) await stream.GetInputStreamAt(0).AsStreamForRead().CopyToAsync(output);
        File.Move(temp, target, true);
    }

    public static Task<BitmapSource?> IconAsync(string path)
    {
        var result = new TaskCompletionSource<BitmapSource?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Shell.Add(() =>
        {
            try { result.SetResult(Icon(path)); }
            catch (Exception) { result.SetResult(null); }
        });
        return result.Task;
    }

    private static BitmapSource? Icon(string path)
    {
        SHCreateItemFromParsingName(path, 0, typeof(IImageFactory).GUID, out var factory);
        nint bitmap = 0;
        try
        {
            const int iconOnly = 4, biggerIsFine = 1;
            if (factory.GetImage(new Size2 { Width = 128, Height = 128 }, iconOnly | biggerIsFine, out bitmap) != 0) return null;
            if (GetObject(bitmap, Marshal.SizeOf<Dib>(), out var dib) == 0 || dib.Bits == 0 || dib.BitsPixel != 32) return null;
            var stride = dib.WidthBytes;
            var pixels = new byte[stride * dib.Height];
            // The shell hands these out bottom-up.
            for (var y = 0; y < dib.Height; y++) Marshal.Copy(dib.Bits + (dib.Height - 1 - y) * stride, pixels, y * stride, stride);
            var opaque = true;
            for (var i = 3; i < pixels.Length && opaque; i += 4) opaque = pixels[i] == 0;
            var image = BitmapSource.Create(dib.Width, dib.Height, 96, 96, opaque ? PixelFormats.Bgr32 : PixelFormats.Pbgra32, null, pixels, stride);
            image.Freeze();
            return image;
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            Marshal.ReleaseComObject(factory);
        }
    }

    private struct Size2 { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Dib { public int Type, Width, Height, WidthBytes; public short Planes, BitsPixel; public nint Bits; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageFactory { [PreserveSig] int GetImage(Size2 size, int flags, out nint bitmap); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, nint context, [MarshalAs(UnmanagedType.LPStruct)] Guid id, [MarshalAs(UnmanagedType.Interface)] out IImageFactory item);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")] private static extern int GetObject(nint item, int size, out Dib dib);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
}
