namespace GameHub.Core;

/// <summary>Whether letters can be read over a pane, measured as accessibility guides do: 4.5 to 1 or more for text.</summary>
public static class Legible
{
    /// <summary>Light that a grey gives off, 0 to 1, from its value as screens store it.</summary>
    public static double Linear(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);

    public static double Contrast(double one, double other)
    {
        double a = Linear(one), b = Linear(other);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Contrast of a letter that is itself a little see-through.</summary>
    public static double Contrast(double ink, double opacity, double behind) => Contrast(ink * opacity + behind * (1 - opacity), behind);

    /// <summary>The ink of a pane that bright: dark letters once they read better than white ones. It takes a clear change to turn.</summary>
    public static bool DarkInk(double pane, bool now) => pane > (now ? 0.46 : 0.49);

    /// <summary>Whether glass with the colour of the wallpaper is the pale kind or the dark one, from what lies behind it. Once chosen, only a wallpaper that is clearly otherwise turns it.</summary>
    /// <param name="now">What it is, or null when it has yet to be chosen.</param>
    public static bool PaleGlass(double behind, bool? now) => behind > (now switch { true => 0.48, false => 0.72, _ => 0.6 });

    /// <summary>How opaque a dark sheet has to be over a pane for its faint white letters to be read.</summary>
    public static double Sheet(double pane, double dark, double opacity = 0.8)
    {
        // The wallpaper is never even: some part of it is brighter than the average.
        pane = Math.Min(1, pane + 0.1);
        for (var part = 0.28; part < 0.96; part += 0.02)
            if (Contrast(1, opacity, pane * (1 - part) + dark * part) >= 6) return part;
        return 0.96;
    }
}
