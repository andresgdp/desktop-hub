namespace GameHub.Core;

public enum GamePlatform { Steam, Epic, Riot, PlayStation2, Standalone }

public enum InstallState
{
    Ready,
    UpdatePending,
    /// <summary>Known to the user (shortcut present) but not registered as installed.</summary>
    NotInstalled,
    /// <summary>The shortcut points at a file that no longer exists.</summary>
    Broken,
}

public enum LaunchKind
{
    /// <summary>Target is a protocol URI handed to the shell (steam://, com.epicgames.launcher://).</summary>
    Uri,
    /// <summary>Target is an executable path.</summary>
    Executable,
}

public sealed record LaunchSpec(
    LaunchKind Kind,
    string Target,
    string? Arguments = null,
    string? WorkingDirectory = null);

/// <summary>Local image paths. Null when no file exists.</summary>
public sealed record Artwork(
    string? Cover = null,
    string? Hero = null,
    string? HeroBlur = null,
    string? Logo = null,
    /// <summary>.ico or .exe from which an icon can be extracted as a last resort.</summary>
    string? IconSource = null);

/// <summary>A game as reported by one detector, before user overrides are applied.</summary>
public sealed record DetectedGame
{
    /// <summary>Stable across scans: "steam:1790600", "epic:Fortnite", "riot:valorant", "ps2:&lt;file name&gt;", "exe:&lt;lowercase path&gt;".</summary>
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required GamePlatform Platform { get; init; }
    public required LaunchSpec Launch { get; init; }
    public InstallState State { get; init; } = InstallState.Ready;
    /// <summary>Any process running from below this folder counts as the game. Null when unknown or shared by several games.</summary>
    public string? InstallDir { get; init; }
    /// <summary>Process names without extension, for games whose folder alone does not identify them.</summary>
    public IReadOnlyList<string> ProcessNames { get; init; } = [];
    public Artwork Artwork { get; init; } = new();
    /// <summary>Playtime reported by the platform. Null when it does not expose it locally.</summary>
    public int? PlatformMinutes { get; init; }
    public DateTimeOffset? PlatformLastPlayed { get; init; }
    /// <summary>True for launchers, drivers and other shortcuts that are not games; hidden by default.</summary>
    public bool IsUtility { get; init; }
}

/// <summary>Every location a detector may read. Tests point these at temporary folders.</summary>
public sealed record DetectionPaths
{
    public required string GamesFolder { get; init; }
    public string? SteamRoot { get; init; }
    public required string EpicManifests { get; init; }
    public required string RiotMetadata { get; init; }
    public string? Pcsx2Exe { get; init; }
    public IReadOnlyList<string> Ps2Folders { get; init; } = [];
    /// <summary>Steam userdata folder name whose playtime is shown. Null means the most recently used one.</summary>
    public string? SteamAccount { get; init; }
}

public interface IGameDetector
{
    string Name { get; }
    /// <summary>Read-only. May throw; the scanner isolates failures per detector.</summary>
    IReadOnlyList<DetectedGame> Detect(DetectionPaths paths);
}

public sealed record ScanResult(IReadOnlyList<DetectedGame> Games, IReadOnlyList<string> Errors);

/// <summary>An app, document or folder shown in one of the user's sections.</summary>
public sealed record HubItem
{
    /// <summary>"item:&lt;lowercase full path&gt;".</summary>
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string SectionId { get; init; }
    /// <summary>The file or folder to open.</summary>
    public required string Path { get; init; }
    public bool IsFolder { get; init; }
    public ItemLook Look { get; init; }
    /// <summary>File from which an icon can be extracted.</summary>
    public string? IconSource { get; init; }
    /// <summary>Image chosen by the user.</summary>
    public string? CustomIcon { get; init; }
    public DateTimeOffset Modified { get; init; }
    public bool Pinned { get; init; }
    /// <summary>Added by hand and gone, or a .lnk whose target no longer exists.</summary>
    public bool Missing { get; init; }
    public bool AddedByHand { get; init; }
}

public sealed record ScanItems(IReadOnlyList<HubItem> Items, IReadOnlyList<string> Errors);
