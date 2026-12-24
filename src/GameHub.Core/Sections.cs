namespace GameHub.Core;

public enum SectionKind { Games, Items }
/// <summary><see cref="Page"/> draws a document as a sheet.</summary>
public enum ItemLook { Icon, Page }
public enum DockEdge { Bottom, Top, Left, Right }
public enum DockShape { Bar, Drop, Line }
public enum WidgetKind { Clock, Date, Weather, Moon, Greeting, Music, Memory }
public enum ClockStyle { Light, Bold, Stacked, Words, Analog, Classic, Dots }
public enum GlassColor { Wallpaper, Neutral, Custom }

/// <summary>A section the user defines: games, or the items of some folders plus others added by hand.</summary>
public sealed class HubSection
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public SectionKind Kind { get; set; } = SectionKind.Items;
    public List<string> Folders { get; set; } = [];
    public bool ShowFolders { get; set; }
    /// <summary>Names under the icons. Null lets the bar decide.</summary>
    public bool? ShowNames { get; set; }
    /// <summary>Paths added by hand, in the user's order.</summary>
    public List<string> Items { get; set; } = [];
    public bool Visible { get; set; } = true;
    public string DockId { get; set; } = "main";
}

public sealed class DockConfig
{
    public required string Id { get; set; }
    public DockEdge Edge { get; set; } = DockEdge.Bottom;
    /// <summary>0 start, 1 center, 2 end.</summary>
    public int Align { get; set; } = 1;
    public double Size { get; set; } = 100;
    public double Gap { get; set; } = 26;
    public DockShape Shape { get; set; } = DockShape.Bar;
    public List<WidgetKind> Widgets { get; set; } = [WidgetKind.Clock];
}

public sealed class GlassConfig
{
    public string Style { get; set; } = "claro";
    public double Blur { get; set; } = 3;
    public double Refraction { get; set; } = 46;
    public double Tint { get; set; } = 12;
    public double Rim { get; set; } = 75;
    public double Round { get; set; } = 100;
    public GlassColor Color { get; set; }
    public string Custom { get; set; } = "#7FA7D9";

    /// <summary>Loads the values of a preset. An unknown name changes nothing.</summary>
    public void Apply(string style)
    {
        (double, double, double, double)? preset = style switch
        {
            "claro" => (3, 46, 12, 75),
            "niebla" => (26, 30, 24, 55),
            "humo" => (14, 34, 62, 60),
            "solido" => (40, 0, 94, 25),
            _ => null,
        };
        if (preset is not { } p) return;
        Style = style;
        (Blur, Refraction, Tint, Rim) = p;
    }
}

public sealed class ClockConfig
{
    public ClockStyle Style { get; set; }
    public bool TwelveHour { get; set; }
}

public sealed class CityPlace
{
    public required string Name { get; set; }
    public string? Region { get; set; }
    public string? Country { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}

public sealed class WeatherConfig
{
    public CityPlace? City { get; set; }
    public bool Fahrenheit { get; set; }
}

/// <summary>User corrections layered over an item.</summary>
public sealed class ItemOverride
{
    public string? Title { get; set; }
    public bool Pinned { get; set; }
    public bool Hidden { get; set; }
    /// <summary>Path of a custom image.</summary>
    public string? Icon { get; set; }
}
