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
    public double StripHeight { get; set; } = 184;
    public bool StripVisible { get; set; } = true;
    public StageSize StageSize { get; set; } = StageSize.Panel;
    public SortMode Sort { get; set; } = SortMode.Recent;
    public bool Animations { get; set; } = true;
    /// <summary>"#RRGGBB", or null to take the accent from each game's artwork.</summary>
    public string? FixedAccent { get; set; }
    /// <summary>Folder of shortcuts shown in "Trabajo".</summary>
    public string? WorkFolder { get; set; }
    /// <summary>Folders shown in "Documentos"; their order is the group order.</summary>
    public List<DocumentFolder> DocumentFolders { get; set; } = [];
}

public sealed class DocumentFolder
{
    public required string Name { get; set; }
    public required string Path { get; set; }
}

/// <summary>User corrections layered over a shelf item.</summary>
public sealed class ShelfOverride
{
    public string? Title { get; set; }
    public bool Pinned { get; set; }
    public bool Hidden { get; set; }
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
    public Dictionary<string, ShelfOverride> Shelf { get; set; } = [];

    public GameOverride OverrideFor(string id)
    {
        if (!Overrides.TryGetValue(id, out var value)) Overrides[id] = value = new GameOverride();
        return value;
    }

    public ShelfOverride ShelfOverrideFor(string id)
    {
        if (!Shelf.TryGetValue(id, out var value)) Shelf[id] = value = new ShelfOverride();
        return value;
    }
}

/// <summary>Loads and saves <see cref="HubData"/> as one JSON file, replaced atomically.</summary>
public sealed class HubStore(string folder)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopGameHub");

    public string Folder { get; } = folder;
    public string ArtworkFolder => Path.Combine(Folder, "artwork");
    private string FilePath => Path.Combine(Folder, "hub.json");

    public HubData Load()
    {
        if (!File.Exists(FilePath)) return new HubData();
        try
        {
            return JsonSerializer.Deserialize<HubData>(File.ReadAllText(FilePath), Options) ?? new HubData();
        }
        catch (JsonException)
        {
            // Keep the unreadable file so nothing the user configured is lost for good.
            File.Copy(FilePath, Path.Combine(Folder, $"hub.damaged-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true);
            return new HubData();
        }
    }

    public void Save(HubData data)
    {
        Directory.CreateDirectory(Folder);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
        File.Move(temp, FilePath, overwrite: true);
    }
}
