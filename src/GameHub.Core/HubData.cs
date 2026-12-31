using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameHub.Core;

public enum StripEdge { Bottom, Top }
public enum StageSize { Panel, FullArea }
public enum SortMode { Recent, Name, MostPlayed }

public sealed class HubSettings
{
    public string? GamesFolder { get; set; }
    public string? SteamAccount { get; set; }
    public StripEdge StripEdge { get; set; } = StripEdge.Bottom;
    public StageSize StageSize { get; set; } = StageSize.Panel;
    public SortMode Sort { get; set; } = SortMode.Recent;
    public bool Animations { get; set; } = true;
    /// <summary>"#RRGGBB", or null to take the accent from each game's artwork.</summary>
    public string? FixedAccent { get; set; }
    public List<DockConfig> Docks { get; set; } = [];
    public List<HubSection> Sections { get; set; } = [];
    public GlassConfig Glass { get; set; } = new();
    public ClockConfig Clock { get; set; } = new();
    /// <summary>The covers of the games move with weight and grow under the pointer.</summary>
    public bool Flow { get; set; } = true;
    /// <summary>Over the windows of other programs, the glass bends and blurs them live. Without it, a bar at rest is simply see-through there.</summary>
    public bool GlassOverWindows { get; set; } = true;
    /// <summary>Opening, moving and finishing things is heard.</summary>
    public bool Sounds { get; set; } = true;
    /// <summary>0 to 100.</summary>
    public double SoundLevel { get; set; } = 50;
    /// <summary>A brush when the pointer goes over the tiles.</summary>
    public bool HoverSounds { get; set; } = true;
    /// <summary>All the bars keep the same distance to the edge of the screen.</summary>
    public bool SameGap { get; set; } = true;
    public WeatherConfig Weather { get; set; } = new();
    public bool OpenOnClick { get; set; }
    /// <summary>A bar that windows cover comes forward when the pointer rests against its edge of the screen.</summary>
    public bool EdgeOpens { get; set; } = true;
    /// <summary>Such as "Ctrl+Alt+Space", with the names Windows gives to the keys. Empty leaves it without a shortcut.</summary>
    public string SearchKeys { get; set; } = "Ctrl+Alt+Space";
    public string LibraryKeys { get; set; } = "Ctrl+Alt+G";
    /// <summary>Size of the open tray: tiles along the edge and lines of them.</summary>
    public int Columns { get; set; } = 9;
    public int Rows { get; set; } = 2;
    /// <summary>A code of <see cref="L.All"/>, or <see cref="L.Auto"/>. Null in data from before there was a choice.</summary>
    public string? Language { get; set; }
    public SignLook TabLook { get; set; } = SignLook.Name;
    /// <summary>Look for a cover on the internet when a game has none.</summary>
    public bool AutoCovers { get; set; } = true;
    /// <summary>Set once the default sections exist, so removing one is remembered.</summary>
    public bool SettledLayout { get; set; }
    /// <summary>The first-run guide has not been finished or skipped yet.</summary>
    public bool WelcomePending { get; set; }
}

/// <summary>User corrections layered over a detected game. Null means "keep what was detected".</summary>
public sealed class GameOverride
{
    public string? Title { get; set; }
    public bool Favorite { get; set; }
    public bool Hidden { get; set; }
    public bool? IsUtility { get; set; }
    public string? Executable { get; set; }
    public string? Arguments { get; set; }
    public string? Cover { get; set; }
    public string? Hero { get; set; }
    public string? Logo { get; set; }
}

public sealed class ManualGame
{
    public required string Id { get; set; }
    public required string Title { get; set; }
    public required string Executable { get; set; }
    public string? Arguments { get; set; }
}

public sealed class TrackedTime
{
    public double Seconds { get; set; }
    public DateTimeOffset? LastPlayed { get; set; }
}

public sealed class HubData
{
    public int Version { get; set; } = 1;
    public HubSettings Settings { get; set; } = new();
    public Dictionary<string, GameOverride> Overrides { get; set; } = [];
    public List<ManualGame> ManualGames { get; set; } = [];
    public Dictionary<string, TrackedTime> Tracked { get; set; } = [];
    public Dictionary<string, ItemOverride> Items { get; set; } = [];
    /// <summary>Games whose cover was already looked for, so that nothing is asked twice.</summary>
    public HashSet<string> CoverSearched { get; set; } = [];
    /// <summary>Games whose background was already looked for on its own.</summary>
    public HashSet<string> HeroSearched { get; set; } = [];

    public GameOverride OverrideFor(string id)
    {
        if (!Overrides.TryGetValue(id, out var value)) Overrides[id] = value = new GameOverride();
        return value;
    }

    public ItemOverride ItemFor(string id)
    {
        if (!Items.TryGetValue(id, out var value)) Items[id] = value = new ItemOverride();
        return value;
    }
}

/// <summary>Loads and saves <see cref="HubData"/> and <see cref="NotesData"/>, each as one JSON file, replaced atomically.</summary>
public sealed class HubStore(string folder)
{
    private const string Main = "hub", Written = "notes";
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new ClockStyleConverter(), new JsonStringEnumConverter() },
    };

    /// <summary>Another data folder, to try the hub without touching one's own.</summary>
    public static string? OwnFolder => Environment.GetEnvironmentVariable("DESKLEAN_DATA") is { Length: > 0 } own ? Path.GetFullPath(own) : null;

    public static string DefaultFolder => OwnFolder ?? FolderIn(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>Data from before it was called Desklean stays where it is: it holds full paths to its own images.</summary>
    public static string FolderIn(string root)
    {
        var former = Path.Combine(root, "DesktopGameHub");
        return File.Exists(Path.Combine(former, Main + ".json")) ? former : Path.Combine(root, "Desklean");
    }

    public string Folder { get; } = folder;
    public string ArtworkFolder => Path.Combine(Folder, "artwork");

    /// <summary>Without a file there is nothing configured yet, and the guide is offered.</summary>
    public HubData Load() => File.Exists(PathOf(Main)) ? Read<HubData>(Main) : new HubData { Settings = { WelcomePending = true, Language = L.Auto } };

    public void Save(HubData data) => Write(Main, data);

    public NotesData LoadNotes() => Read<NotesData>(Written);

    public void SaveNotes(NotesData notes) => Write(Written, notes);

    private string PathOf(string name) => Path.Combine(Folder, name + ".json");

    private T Read<T>(string name) where T : new()
    {
        var path = PathOf(name);
        if (!File.Exists(path)) return new T();
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? new T();
        }
        catch (JsonException)
        {
            // Keep the unreadable file so nothing the user configured is lost for good.
            File.Copy(path, Path.Combine(Folder, $"{name}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true);
            return new T();
        }
    }

    private void Write<T>(string name, T data)
    {
        Directory.CreateDirectory(Folder);
        var temp = PathOf(name) + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
        File.Move(temp, PathOf(name), overwrite: true);
    }
}
