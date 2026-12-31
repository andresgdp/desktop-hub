namespace GameHub.Core;

/// <summary>Boards and task lists hold what the user writes; see <see cref="NotesData"/>.</summary>
public enum SectionKind { Games, Items, Board, Tasks }
/// <summary><see cref="Page"/> draws a document as a sheet.</summary>
public enum ItemLook { Icon, Page }
/// <summary>How the items of a section are sorted until they are arranged by hand. Dates are those of the files.</summary>
public enum ItemSort { Auto, Name, Newest, Oldest, Type }
public enum DockEdge { Bottom, Top, Left, Right }
public enum DockShape { Bar, Drop, Line }
public enum WidgetKind { Clock, Date, Weather, Moon, Greeting, Music, Memory }
public enum ClockStyle { Light, Bold, Stacked, Words, Analog, Classic, Dots, Flip, Segments, Face, Icon, Thick, Minimal, Twelve, Panel, Banner, Terminal, Split }
public enum GlassColor { Wallpaper, Neutral, Custom }
/// <summary>How the glass moves: without rebound, flowing, or springy.</summary>
public enum GlassMotion { Calm, Liquid, Elastic }
/// <summary>How a bar or a tab says what it holds.</summary>
public enum SignLook { Icon, Name, Both, None }

/// <summary>A section the user defines: games, the items of some folders plus others added by hand, a board or a list of tasks.</summary>
public sealed class HubSection
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public SectionKind Kind { get; set; } = SectionKind.Items;
    public List<string> Folders { get; set; } = [];
    public bool ShowFolders { get; set; }
    /// <summary>Names under the icons. Null lets the bar decide.</summary>
    public bool? ShowNames { get; set; }
    /// <summary>Name of the drawing that stands for the section. Null takes the one that suits its name.</summary>
    public string? Icon { get; set; }
    /// <summary>Paths added by hand, in the user's order.</summary>
    public List<string> Items { get; set; } = [];
    /// <summary>Paths of its folders that the user does not want in this section.</summary>
    public List<string> Removed { get; set; } = [];
    /// <summary>Paths added by hand and taken out again, the last one at the end, to offer them back.</summary>
    public List<string> Dropped { get; set; } = [];
    /// <summary>Ids of its items or games as the user arranged them. Empty leaves the one of <see cref="Sort"/>.</summary>
    public List<string> Order { get; set; } = [];
    /// <summary>Only for items; games follow the setting they share with the library.</summary>
    public ItemSort Sort { get; set; }
    /// <summary>Size of a board or a list, before the scale of the bar. Null leaves the usual one. Other sections take that of their bar.</summary>
    public double? PinnedWidth { get; set; }
    public double? PinnedHeight { get; set; }
    public bool Visible { get; set; } = true;
    public string DockId { get; set; } = "main";
}

public sealed class DockConfig
{
    public required string Id { get; set; }
    /// <summary>The monitor it is on, by the name Windows gives to the device. Null is the main one, whichever that is.</summary>
    public string? Screen { get; set; }
    public DockEdge Edge { get; set; } = DockEdge.Bottom;
    /// <summary>0 start, 1 center, 2 end.</summary>
    public int Align { get; set; } = 1;
    /// <summary>
    /// Where the user left it by hand, as fractions of the work area: the middle of the bar along its edge, and the
    /// side from which it opens. Null while it is in one of the twelve places given by <see cref="Edge"/> and <see cref="Align"/>.
    /// </summary>
    public double? X { get; set; }
    public double? Y { get; set; }
    public double Size { get; set; } = 100;
    /// <summary>
    /// Room for things in the open bar, along its edge of the screen and away from it, before <see cref="Size"/>.
    /// It is the same pinned or not. Null follows <see cref="HubSettings.Columns"/> and <see cref="HubSettings.Rows"/>.
    /// </summary>
    public double? Long { get; set; }
    public double? Deep { get; set; }
    /// <summary>Size of the icons and covers in it, as a percentage, apart from that of the bar.</summary>
    public double Things { get; set; } = 100;
    public double Gap { get; set; } = 26;
    public DockShape Shape { get; set; } = DockShape.Bar;
    public List<WidgetKind> Widgets { get; set; } = [WidgetKind.Clock];
    /// <summary>How this bar tells the time. Null follows <see cref="HubSettings.Clock"/>.</summary>
    public ClockStyle? Clock { get; set; }
    /// <summary>Stays over the windows of other programs, except when one fills the screen.</summary>
    public bool OnTop { get; set; }
    /// <summary>What a bar with its own section shows at rest, before its widgets.</summary>
    public SignLook Sign { get; set; } = SignLook.Icon;
    /// <summary>Id of the section with which the bar stays open. Null, as by default, closes it when the pointer leaves.</summary>
    public string? Pinned { get; set; }

    public DockConfig Copy()
    {
        var copy = (DockConfig)MemberwiseClone();
        copy.Widgets = [.. Widgets];
        return copy;
    }
}

public sealed class GlassConfig
{
    public string Style { get; set; } = "claro";
    /// <summary>Below a few pixels the pane is truly see-through; above, it frosts what lies behind.</summary>
    public double Blur { get; set; }
    public double Refraction { get; set; } = 55;
    /// <summary>How much of the colour covers the wallpaper: 0 is clear glass, 100 is opaque.</summary>
    public double Tint { get; set; } = 4;
    public double Rim { get; set; } = 80;
    /// <summary>White veil that lightens the pane.</summary>
    public double Bright { get; set; } = 10;
    /// <summary>How far the edge splits the light into colours.</summary>
    public double Prism { get; set; } = 35;
    public double Shadow { get; set; } = 35;
    public GlassMotion Motion { get; set; } = GlassMotion.Liquid;
    public double Round { get; set; } = 100;
    public GlassColor Color { get; set; }
    public string Custom { get; set; } = "#7FA7D9";

    /// <summary>
    /// The edge bends what moves behind it, which has to be drawn again and again when the wallpaper is animated. With
    /// frost, little curve or much colour it would not be seen, and it costs nothing.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Follows => this is { Blur: < 6, Tint: < 40, Refraction: >= 10 };

    /// <summary>What lies behind is seen sharp through it.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool TooClear => this is { Blur: < 6, Tint: < 70 };

    public GlassConfig Copy() => (GlassConfig)MemberwiseClone();

    /// <summary>Every value is still the one its style came with.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Untouched
    {
        get
        {
            var plain = Copy();
            plain.Apply(Style);
            return (Blur, Refraction, Tint, Rim, Bright, Prism, Shadow) == (plain.Blur, plain.Refraction, plain.Tint, plain.Rim, plain.Bright, plain.Prism, plain.Shadow);
        }
    }

    /// <summary>The same glass turned into fog. It keeps its colour, its shape and its movement.</summary>
    public GlassConfig Foggy()
    {
        var tint = Tint;
        var fog = (GlassConfig)MemberwiseClone();
        fog.Apply("niebla");
        fog.Tint = tint;
        return fog;
    }

    /// <summary>Uses a colour of the user's own, with enough of it to be seen.</summary>
    public void Dye(string? hex = null)
    {
        Color = GlassColor.Custom;
        if (hex is not null) Custom = hex;
        Tint = Math.Max(Tint, 45);
    }

    /// <summary>Loads the values of a preset. An unknown name changes nothing.</summary>
    public void Apply(string style)
    {
        double[]? preset = style switch
        {
            // Blur, refraction, tint, rim, brightness, prism, shadow.
            "claro" => [0, 55, 4, 80, 10, 35, 35],
            "prisma" => [0, 80, 0, 115, 4, 100, 25],
            "niebla" => [28, 30, 0, 60, 50, 15, 30],
            "humo" => [8, 40, 50, 65, 0, 25, 50],
            "solido" => [40, 0, 96, 25, 0, 0, 40],
            _ => null,
        };
        if (preset is null) return;
        Style = style;
        (Blur, Refraction, Tint, Rim, Bright, Prism, Shadow) = (preset[0], preset[1], preset[2], preset[3], preset[4], preset[5], preset[6]);
    }
}

/// <summary>Reads the clocks there no longer are as the closest one, so that they do not spoil the whole file.</summary>
public sealed class ClockStyleConverter : System.Text.Json.Serialization.JsonConverter<ClockStyle>
{
    public override ClockStyle Read(ref System.Text.Json.Utf8JsonReader reader, Type type, System.Text.Json.JsonSerializerOptions options)
    {
        if (reader.TokenType != System.Text.Json.JsonTokenType.String) throw new System.Text.Json.JsonException();
        return reader.GetString() switch
        {
            "Roman" => ClockStyle.Face, "Numerals" => ClockStyle.Classic, "Ring" => ClockStyle.Minimal, "Orbit" => ClockStyle.Twelve,
            "Bauhaus" => ClockStyle.Thick, "Outline" => ClockStyle.Bold, "Duo" => ClockStyle.Split,
            var name => Enum.TryParse<ClockStyle>(name, true, out var style) && Enum.IsDefined(style) ? style : ClockStyle.Light,
        };
    }

    public override void Write(System.Text.Json.Utf8JsonWriter writer, ClockStyle value, System.Text.Json.JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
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
