using System.Runtime.InteropServices;

namespace GameHub.Core.Detection;

/// <summary>Loose .lnk and .exe files at the top level of the games folder.</summary>
public sealed class FolderDetector : IGameDetector
{
    private const string Minecraft = "Minecraft Launcher";

    private static readonly string[] UtilityNames =
        ["Akko", "DS4Windows", "XOutput", "PCSX2", "eden", "Roblox Studio", "Riot Client", "Rockstar Games Launcher"];

    private static readonly string[] UtilityWords =
        ["launcher", "driver", "client", "studio", "updater", "setup", "uninstall"];

    private static readonly string[] ExecutableExtensions = [".exe", ".bat", ".cmd"];

    public string Name => "Games folder";

    public IReadOnlyList<DetectedGame> Detect(DetectionPaths paths)
    {
        var games = new List<DetectedGame>();

        foreach (var file in FileText.FilesIn(paths.GamesFolder, ".lnk"))
        {
            LinkShortcut link;
            try { link = ShortcutReader.ReadLnk(file); }
            catch (Exception e) when (e is IOException or COMException) { continue; }
            if (RiotDetector.ProductOf(link) is not null) continue;

            if (link.Target.Length == 0)
            {
                // Shell items (Store apps) have no file path; the shell can still open the shortcut.
                games.Add(Create(paths, file, Path.GetFullPath(file), null, null, InstallState.Ready));
                continue;
            }

            var target = Path.GetFullPath(link.Target, Path.GetFullPath(paths.GamesFolder));
            var exists = File.Exists(target);
            var isExecutable = ExecutableExtensions.Contains(Path.GetExtension(target), StringComparer.OrdinalIgnoreCase);
            if (!isExecutable && (exists || Directory.Exists(target))) continue;

            games.Add(Create(paths, file, target,
                link.Arguments.Length == 0 ? null : link.Arguments,
                link.WorkingDirectory.Length == 0 ? Path.GetDirectoryName(target) : link.WorkingDirectory,
                exists ? InstallState.Ready : InstallState.Broken));
        }

        foreach (var file in FileText.FilesIn(paths.GamesFolder, ".exe"))
        {
            var target = Path.GetFullPath(file);
            games.Add(Create(paths, file, target, null, Path.GetDirectoryName(target), InstallState.Ready));
        }

        return games;
    }

    private static DetectedGame Create(
        DetectionPaths paths, string file, string target, string? arguments, string? workingDirectory, InstallState state)
    {
        var title = Path.GetFileNameWithoutExtension(file);
        if (title.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) title = title[..^4];

        var isMinecraft = title.Equals(Minecraft, StringComparison.OrdinalIgnoreCase);
        var installDir = isMinecraft ? null : InstallDirs.FromExecutable(target, paths.GamesFolder);
        IReadOnlyList<string> processNames = isMinecraft
            ? ["MinecraftLauncher", "Minecraft.Windows", "javaw"]
            : installDir is null ? [Path.GetFileNameWithoutExtension(target)] : [];

        return new DetectedGame
        {
            Id = "exe:" + target.ToLowerInvariant(),
            Title = isMinecraft ? "Minecraft" : title,
            Platform = GamePlatform.Standalone,
            Launch = new LaunchSpec(LaunchKind.Executable, target, arguments, workingDirectory),
            State = state,
            InstallDir = installDir,
            ProcessNames = processNames,
            Artwork = new Artwork(IconSource: File.Exists(target) ? target : null),
            IsUtility = !isMinecraft && IsUtility(title),
        };
    }

    // Short names match whole words so that, for instance, "Garden of Eden" stays a game.
    private static bool IsUtility(string title) =>
        UtilityWords.Any(w => title.Contains(w, StringComparison.OrdinalIgnoreCase))
        || UtilityNames.Any(n => title.Equals(n, StringComparison.OrdinalIgnoreCase)
            || (n != "eden" && title.StartsWith(n + " ", StringComparison.OrdinalIgnoreCase)));
}
