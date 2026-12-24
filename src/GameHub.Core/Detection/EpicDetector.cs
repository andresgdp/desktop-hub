using System.Text.Json;

namespace GameHub.Core.Detection;

public sealed class EpicDetector : IGameDetector
{
    private const string Scheme = "com.epicgames.launcher://apps/";

    public string Name => "Epic";

    public IReadOnlyList<DetectedGame> Detect(DetectionPaths paths)
    {
        var shortcuts = ReadShortcuts(paths.GamesFolder);
        var games = new Dictionary<string, DetectedGame>(StringComparer.OrdinalIgnoreCase);
        var incomplete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in FileText.FilesIn(paths.EpicManifests, ".item"))
        {
            JsonElement item;
            try
            {
                using var document = JsonDocument.Parse(FileText.ReadShared(file));
                item = document.RootElement.Clone();
            }
            catch (Exception e) when (e is JsonException or IOException) { continue; }
            if (item.ValueKind != JsonValueKind.Object) continue;

            var appName = Text(item, "AppName");
            var exe = Text(item, "LaunchExecutable");
            var mainGame = Text(item, "MainGameAppName");
            if (appName.Length == 0 || exe.Length == 0) continue;
            if (mainGame.Length > 0 && !mainGame.Equals(appName, StringComparison.OrdinalIgnoreCase)) continue;
            if (item.TryGetProperty("bIsIncompleteInstall", out var flag) && flag.ValueKind == JsonValueKind.True)
            {
                incomplete.Add(appName);
                continue;
            }

            var location = Text(item, "InstallLocation");
            var installDir = location.Length == 0 ? null : Path.GetFullPath(location);
            var title = Text(item, "DisplayName");
            var icon = shortcuts.GetValueOrDefault(appName)?.IconFile;
            if (icon is null || !File.Exists(icon))
            {
                var fallback = installDir is null ? null : Path.GetFullPath(Path.Combine(installDir, exe));
                icon = File.Exists(fallback) ? fallback : null;
            }
            var uri = $"{Scheme}{Text(item, "CatalogNamespace")}%3A{Text(item, "CatalogItemId")}%3A{appName}?action=launch&silent=true";

            games[appName] = new DetectedGame
            {
                Id = "epic:" + appName,
                Title = title.Length == 0 ? appName : title,
                Platform = GamePlatform.Epic,
                Launch = new LaunchSpec(LaunchKind.Uri, uri),
                State = installDir is not null && Directory.Exists(installDir) ? InstallState.Ready : InstallState.Broken,
                InstallDir = installDir,
                Artwork = new Artwork(IconSource: icon),
            };
        }

        foreach (var (appName, shortcut) in shortcuts)
        {
            if (games.ContainsKey(appName)) continue;
            var icon = shortcut.IconFile is not null && File.Exists(shortcut.IconFile) ? shortcut.IconFile : null;
            var ready = icon is not null && !incomplete.Contains(appName);
            var isExe = icon is not null && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            games[appName] = new DetectedGame
            {
                Id = "epic:" + appName,
                Title = shortcut.Title,
                Platform = GamePlatform.Epic,
                Launch = new LaunchSpec(LaunchKind.Uri, shortcut.Url),
                State = ready ? InstallState.Ready : InstallState.NotInstalled,
                InstallDir = ready && isExe ? InstallDirs.FromExecutable(icon!, paths.GamesFolder) : null,
                Artwork = new Artwork(IconSource: icon),
            };
        }

        return [.. games.Values];
    }

    private sealed record Shortcut(string Title, string Url, string? IconFile);

    private static Dictionary<string, Shortcut> ReadShortcuts(string gamesFolder)
    {
        var result = new Dictionary<string, Shortcut>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in FileText.FilesIn(gamesFolder, ".url"))
        {
            var shortcut = ShortcutReader.ReadUrl(file);
            if (shortcut is null || !shortcut.Url.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)) continue;
            // The segment is either "AppName" or "namespace%3Aitem%3AAppName".
            var segment = shortcut.Url[Scheme.Length..].Split('?')[0].TrimEnd('/');
            var appName = Uri.UnescapeDataString(segment).Split(':')[^1];
            if (appName.Length > 0)
                result.TryAdd(appName, new Shortcut(Path.GetFileNameWithoutExtension(file), shortcut.Url, shortcut.IconFile));
        }
        return result;
    }

    private static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
}
