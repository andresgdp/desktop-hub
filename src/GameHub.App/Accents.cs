using System.Windows;
using System.Windows.Media;
using GameHub.Core;

namespace GameHub.App;

/// <summary>The colour that each game lends to the library.</summary>
public static class Accents
{
    public static Task<Color> For(Hub hub, HubGame game) =>
        hub.Settings.FixedAccent is { } hex && ColorConverter.ConvertFromString(hex) is Color fixedColor
            ? Task.FromResult(fixedColor)
            : Images.AccentAsync(game.Artwork);

    public static void Paint(ResourceDictionary resources, Color accent)
    {
        var ink = Color.FromRgb(0x10, 0x14, 0x1E);
        resources["Accent"] = Frozen(accent);
        resources["OnAccent"] = Frozen(Images.Luminance(accent) > 0.22 ? Images.Mix(ink, accent, 0.06) : Colors.White);
        resources["Base"] = Frozen(Images.Mix(ink, accent, 0.07));
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }
}
