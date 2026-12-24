using System.Text.RegularExpressions;

namespace GameHub.Core.Detection;

public sealed partial class RiotDetector : IGameDetector
{
    private const string ClientExe = "RiotClientServices.exe";

    public string Name => "Riot";

    public IReadOnlyList<DetectedGame> Detect(DetectionPaths paths)
    {
        var games = new List<DetectedGame>();
        foreach (var file in FileText.FilesIn(paths.GamesFolder, ".lnk"))
        {
            LinkShortcut link;
            try { link = ShortcutReader.ReadLnk(file); }
            catch (Exception e) when (e is IOException or System.Runtime.InteropServices.COMException) { continue; }

            if (ProductOf(link) is not { } product) continue;
            var target = Path.GetFullPath(link.Target);
            var installed = File.Exists(target);
            var state = !installed ? InstallState.Broken
                : HasMetadata(paths.RiotMetadata, product) ? InstallState.Ready
                : InstallState.NotInstalled;

            games.Add(new DetectedGame
            {
                Id = "riot:" + product,
                Title = Path.GetFileNameWithoutExtension(file),
                Platform = GamePlatform.Riot,
                Launch = new LaunchSpec(LaunchKind.Executable, target, link.Arguments,
                    Path.GetDirectoryName(target)),
                State = state,
                ProcessNames = product.ToLowerInvariant() switch
                {
                    "league_of_legends" => ["LeagueClientUx", "League of Legends"],
                    "valorant" => ["VALORANT-Win64-Shipping"],
                    _ => [],
                },
                Artwork = new Artwork(IconSource: Icon(paths.RiotMetadata, product) ?? (installed ? target : null)),
            });
        }
        return games;
    }

    /// <summary>The product a shortcut launches through the Riot client, or null for anything else.</summary>
    internal static string? ProductOf(LinkShortcut link)
    {
        if (!Path.GetFileName(link.Target).Equals(ClientExe, StringComparison.OrdinalIgnoreCase)) return null;
        var match = LaunchProduct().Match(link.Arguments);
        return match.Success ? match.Groups[1].Value : null;
    }

    // Unknown when the metadata folder itself is absent.
    private static bool HasMetadata(string metadata, string product) =>
        !Directory.Exists(metadata) || Directory.EnumerateDirectories(metadata, product + ".*").Any();

    private static string? Icon(string metadata, string product) =>
        FileText.FilesIn(Path.Combine(metadata, product + ".live"), ".ico").FirstOrDefault();

    [GeneratedRegex(@"--launch-product=([A-Za-z0-9_\-]+)", RegexOptions.IgnoreCase)]
    private static partial Regex LaunchProduct();
}
