using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameHub.Core;

namespace GameHub.App;

/// <summary>Decodes images off the UI thread, at the size they are shown, and forgets the ones nobody displays.</summary>
public static class Images
{
    private static readonly ConcurrentDictionary<(string Path, int Width), WeakReference<BitmapSource>> Cache = new();
    private static readonly ConcurrentDictionary<string, Color?> Accents = new();

    public static Task<BitmapSource?> LoadAsync(string? path, int width) =>
        path is null ? Task.FromResult<BitmapSource?>(null) : Task.Run(() => Load(path, width));

    /// <summary>A logo without the transparent margin many of them carry, so it lines up with the text.</summary>
    public static async Task<BitmapSource?> LogoAsync(string? path) =>
        await LoadAsync(path, 640) is { } image ? await Task.Run(() => Trim(image)) : null;

    private static BitmapSource Trim(BitmapSource source)
    {
        var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int width = bitmap.PixelWidth, height = bitmap.PixelHeight, left = width, top = height, right = -1, bottom = -1;
        var pixels = new byte[width * 4 * height];
        bitmap.CopyPixels(pixels, width * 4, 0);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (pixels[(y * width + x) * 4 + 3] < 24) continue;
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
        if (right < 0) return source;
        var cropped = new CroppedBitmap(source, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
        cropped.Freeze();
        return cropped;
    }

    public static void Forget(params string?[] paths)
    {
        foreach (var key in Cache.Keys.Where(k => paths.Contains(k.Path))) Cache.TryRemove(key, out _);
        foreach (var p in paths) if (p is not null) Accents.TryRemove(p, out _);
    }

    private static BitmapSource? Load(string path, int width)
    {
        if (Cache.TryGetValue((path, width), out var weak) && weak.TryGetTarget(out var hit)) return hit;
        var image = Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".ico" or ".dll" ? Icon(path) : Decode(path, width);
        if (image is not null) Cache[(path, width)] = new WeakReference<BitmapSource>(image);
        return image;
    }

    private static BitmapSource? Decode(string path, int width)
    {
        try
        {
            using var file = File.OpenRead(path);
            var natural = BitmapFrame.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth;
            file.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = Math.Min(natural, width);
            image.StreamSource = file;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or FileFormatException)
        {
            return null;
        }
    }

    private static BitmapSource? Icon(string path)
    {
        if (Native.PrivateExtractIcons(path, 0, 256, 256, out var handle, out _, 1, 0) is 0 or uint.MaxValue || handle == 0) return null;
        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { Native.DestroyIcon(handle); }
    }

    /// <summary>The most characteristic color of a game's artwork, light enough to sit on a dark background.</summary>
    public static async Task<Color> AccentAsync(Artwork art)
    {
        foreach (var path in new[] { art.Cover, art.Hero, art.IconSource })
        {
            if (path is null) continue;
            if (!Accents.TryGetValue(path, out var color))
            {
                color = await Task.Run(() => Load(path, 48) is { } image ? Dominant(image) : null);
                Accents[path] = color;
            }
            if (color is { } found) return found;
        }
        return Color.FromRgb(0x8F, 0xB4, 0xE8);
    }

    private static Color? Dominant(BitmapSource source)
    {
        var bitmap = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);

        // Twelve hue buckets, each pixel weighted by how vivid it is.
        var weight = new double[12];
        var sum = new (double R, double G, double B)[12];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            double b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), chroma = max - min;
            if (pixels[i + 3] < 128 || chroma < 40) continue;
            var hue = max == r ? (g - b) / chroma : max == g ? 2 + (b - r) / chroma : 4 + (r - g) / chroma;
            var bucket = (int)((hue + 6) % 6 * 2) % 12;
            var w = chroma * max;
            weight[bucket] += w;
            sum[bucket] = (sum[bucket].R + r * w, sum[bucket].G + g * w, sum[bucket].B + b * w);
        }
        var best = Array.IndexOf(weight, weight.Max());
        if (weight[best] == 0) return null;
        var (sr, sg, sb) = sum[best];
        return Lighten(Color.FromRgb((byte)(sr / weight[best]), (byte)(sg / weight[best]), (byte)(sb / weight[best])));
    }

    private static Color Lighten(Color c)
    {
        while (Luminance(c) < 0.32) c = Mix(c, Colors.White, 0.08);
        return c;
    }

    public static double Luminance(Color c) => 0.2126 * c.ScR + 0.7152 * c.ScG + 0.0722 * c.ScB;

    public static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * amount), (byte)(a.G + (b.G - a.G) * amount), (byte)(a.B + (b.B - a.B) * amount));
}
