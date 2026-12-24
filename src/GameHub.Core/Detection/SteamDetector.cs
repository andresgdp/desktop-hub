using System.Globalization;
using System.Text.RegularExpressions;

namespace GameHub.Core.Detection;

public sealed partial class SteamDetector : IGameDetector
{
    private const string Redistributables = "228980";
    private const string WallpaperEngine = "431960";
    private const int FlagUpdateRequired = 2;
    private const int FlagInstalled = 4;

    public string Name => "Steam";

    public IReadOnlyList<DetectedGame> Detect(DetectionPaths paths)
    {
        var shortcuts = ReadShortcuts(paths.GamesFolder);
        var root = paths.SteamRoot;
        var hasRoot = root is not null && Directory.Exists(root);
        var stats = hasRoot ? ReadStats(root!, paths.SteamAccount) : null;
        var games = new Dictionary<string, DetectedGame>();

        DetectedGame Create(string appId, string title, InstallState state, string? installDir)
        {
            var icon = shortcuts.GetValueOrDefault(appId).IconFile;
            if (icon is not null && !File.Exists(icon)) icon = null;
            var app = stats?.Find(appId);
            return new DetectedGame
            {
                Id = "steam:" + appId,
                Title = title,
                Platform = GamePlatform.Steam,
                Launch = new LaunchSpec(LaunchKind.Uri, "steam://rungameid/" + appId),
                State = state,
                InstallDir = installDir,
                Artwork = hasRoot ? ResolveArtwork(root!, appId, icon) : new Artwork(IconSource: icon),
                PlatformMinutes = Number(app?.GetString("Playtime")) is { } minutes ? (int)minutes : null,
                PlatformLastPlayed = Number(app?.GetString("LastPlayed")) is { } unix and > 0 and < 253402300800
                    ? DateTimeOffset.FromUnixTimeSeconds(unix)
                    : null,
                IsUtility = appId == WallpaperEngine,
            };
        }

        foreach (var library in hasRoot ? Libraries(root!) : [])
        {
            var steamApps = Path.Combine(library, "steamapps");
            foreach (var manifest in FileText.FilesIn(steamApps, ".acf"))
            {
                if (!Path.GetFileName(manifest).StartsWith("appmanifest_", StringComparison.OrdinalIgnoreCase)) continue;
                VdfNode? app;
                try { app = Vdf.ParseFile(manifest).Find("AppState"); }
                catch (IOException) { continue; }

                var appId = app?.GetString("appid");
                var title = app?.GetString("name");
                var folder = app?.GetString("installdir");
                if (appId is null || appId == Redistributables || string.IsNullOrEmpty(title)) continue;

                var flags = Number(app!.GetString("StateFlags")) ?? 0;
                var state = (flags & FlagInstalled) == 0 ? InstallState.NotInstalled
                    : (flags & FlagUpdateRequired) != 0 ? InstallState.UpdatePending
                    : InstallState.Ready;
                // A stale manifest in a second library must not hide the installed one.
                if (games.TryGetValue(appId, out var known) && known.State != InstallState.NotInstalled) continue;
                games[appId] = Create(appId, title, state,
                    string.IsNullOrEmpty(folder) ? null : Path.Combine(steamApps, "common", folder));
            }
        }

        foreach (var (appId, shortcut) in shortcuts)
        {
            if (appId != Redistributables && !games.ContainsKey(appId))
                games[appId] = Create(appId, shortcut.Title, InstallState.NotInstalled, null);
        }

        return [.. games.Values];
    }

    public static Artwork ResolveArtwork(string steamRoot, string appId, string? iconSource = null)
    {
        var folder = Path.Combine(steamRoot, "appcache", "librarycache", appId);
        if (!Directory.Exists(folder)) return new Artwork(IconSource: iconSource);

        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

        string? Exact(string name) =>
            files.FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        string? Prefixed(string prefix) => files.FirstOrDefault(f =>
            Path.GetFileName(f).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase));

        return new Artwork(
            Cover: Exact("library_600x900.jpg") ?? Prefixed("library_600x900")
                ?? Exact("library_capsule.jpg") ?? Prefixed("library_capsule"),
            Hero: Exact("library_hero.jpg"),
            HeroBlur: Exact("library_hero_blur.jpg"),
            Logo: Exact("logo.png"),
            IconSource: iconSource);
    }

    private static IEnumerable<string> Libraries(string root)
    {
        var libraries = new List<string> { root };
        var index = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (File.Exists(index) && Vdf.ParseFile(index).Find("libraryfolders") is { } folders)
        {
            foreach (var (key, node) in folders.Children)
            {
                // Old format: "1" "D:\\Library". New format: "1" { "path" "D:\\Library" }.
                var path = node.GetString("path") ?? (Number(key) is null ? null : node.Value);
                if (!string.IsNullOrEmpty(path)) libraries.Add(path);
            }
        }
        return libraries
            .Select(l => Path.TrimEndingDirectorySeparator(Path.GetFullPath(l)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(Directory.Exists);
    }

    /// <summary>The "apps" section of one account. Accounts are never mixed.</summary>
    private static VdfNode? ReadStats(string root, string? account)
    {
        var userData = Path.Combine(root, "userdata");
        if (!Directory.Exists(userData)) return null;

        var config = (account is not null
                ? [Path.Combine(userData, account)]
                : Directory.EnumerateDirectories(userData))
            .Select(d => new FileInfo(Path.Combine(d, "config", "localconfig.vdf")))
            .Where(f => f.Exists)
            .MaxBy(f => f.LastWriteTimeUtc);

        return config is null
            ? null
            : Vdf.ParseFile(config.FullName).Find("UserLocalConfigStore", "Software", "Valve", "Steam", "apps");
    }

    private static Dictionary<string, (string Title, string? IconFile)> ReadShortcuts(string gamesFolder)
    {
        var result = new Dictionary<string, (string, string?)>();
        foreach (var file in FileText.FilesIn(gamesFolder, ".url"))
        {
            var shortcut = ShortcutReader.ReadUrl(file);
            if (shortcut is null) continue;
            var match = RunGameUrl().Match(shortcut.Url);
            if (match.Success)
                result.TryAdd(match.Groups[1].Value, (Path.GetFileNameWithoutExtension(file), shortcut.IconFile));
        }
        return result;
    }

    private static long? Number(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    [GeneratedRegex(@"^steam://rungameid/(\d+)/?$", RegexOptions.IgnoreCase)]
    private static partial Regex RunGameUrl();
}
