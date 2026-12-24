using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GameHub.Core.Detection;

public sealed partial class Ps2Detector : IGameDetector
{
    private static readonly string[] DiscExtensions = [".iso", ".chd", ".cso", ".bin"];
    private static readonly string[] CoverExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    public string Name => "PlayStation 2";

    public IReadOnlyList<DetectedGame> Detect(DetectionPaths paths)
    {
        var emulator = paths.Pcsx2Exe;
        var available = emulator is not null && File.Exists(emulator);
        var covers = available ? Covers(Path.GetDirectoryName(Path.GetFullPath(emulator!))!) : [];
        var processName = emulator is null ? "pcsx2-qt" : Path.GetFileNameWithoutExtension(emulator);
        var search = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var games = new List<DetectedGame>();

        var discs = paths.Ps2Folders
            .Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*", search))
            .Where(f => DiscExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);

        foreach (var disc in discs)
        {
            var fileName = Path.GetFileNameWithoutExtension(disc);
            var title = CleanTitle(fileName);
            var cover = covers.GetValueOrDefault(Normalize(fileName)) ?? covers.GetValueOrDefault(Normalize(title));
            games.Add(new DetectedGame
            {
                Id = "ps2:" + fileName.Trim().ToLowerInvariant(),
                Title = title,
                Platform = GamePlatform.PlayStation2,
                Launch = new LaunchSpec(LaunchKind.Executable, emulator ?? "pcsx2-qt.exe",
                    $"-batch -fullscreen -- \"{Path.GetFullPath(disc)}\"",
                    available ? Path.GetDirectoryName(emulator) : null),
                State = available ? InstallState.Ready : InstallState.Broken,
                ProcessNames = [processName],
                Artwork = new Artwork(Cover: cover, IconSource: available ? emulator : null),
            });
        }
        return games;
    }

    internal static string CleanTitle(string fileName)
    {
        var title = Spaces().Replace(Tags().Replace(fileName, " ").Replace('_', ' '), " ").Trim();
        return title.Length == 0 ? fileName : title;
    }

    private static Dictionary<string, string> Covers(string emulatorFolder)
    {
        var covers = new Dictionary<string, string>();
        foreach (var name in new[] { "covers", "Caratulas" })
        {
            var folder = Path.Combine(emulatorFolder, name);
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.OrdinalIgnoreCase))
            {
                if (!CoverExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)) continue;
                var stem = Path.GetFileNameWithoutExtension(file);
                foreach (var key in new[] { Normalize(stem), Normalize(CleanTitle(stem)) })
                {
                    if (key.Length > 0) covers.TryAdd(key, file);
                }
            }
        }
        return covers;
    }

    // Lowercase letters and digits only, without accents.
    private static string Normalize(string value) => string.Concat(value
        .Normalize(NormalizationForm.FormD)
        .Where(c => char.IsLetterOrDigit(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
        .Select(char.ToLowerInvariant));

    [GeneratedRegex(@"\([^()]*\)|\[[^\[\]]*\]")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
