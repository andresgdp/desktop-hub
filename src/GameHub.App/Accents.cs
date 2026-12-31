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
        resources["Accent"] = Frozen(accent);
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }
}
