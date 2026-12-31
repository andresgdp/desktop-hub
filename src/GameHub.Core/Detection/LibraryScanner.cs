using Microsoft.Win32;

namespace GameHub.Core.Detection;

public sealed class LibraryScanner
{
    private readonly IReadOnlyList<IGameDetector> _detectors;

    public LibraryScanner()
        : this([new SteamDetector(), new EpicDetector(), new RiotDetector(), new Ps2Detector(), new FolderDetector()])
    {
    }

    public LibraryScanner(IReadOnlyList<IGameDetector> detectors) => _detectors = detectors;

    /// <summary>Runs every detector. When two report the same Id, the first one wins.</summary>
    public ScanResult Scan(DetectionPaths paths)
    {
        var games = new List<DetectedGame>();
        var errors = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!Directory.Exists(paths.GamesFolder)) errors.Add(L.F($"No se encuentra la carpeta: {paths.GamesFolder}"));

        foreach (var detector in _detectors)
        {
            try
            {
                games.AddRange(detector.Detect(paths).Where(g => seen.Add(g.Id)));
            }
            catch (Exception e)
            {
                errors.Add($"{detector.Name}: {e.Message}");
            }
        }
        return new ScanResult(games, errors);
    }

    public static DetectionPaths DefaultPaths(string gamesFolder)
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var pcsx2 = Path.Combine(gamesFolder, "pcsx2", "pcsx2-qt.exe");
        var ps2 = Path.Combine(gamesFolder, "Juegos X", "Juegos Ps2");
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

        return new DetectionPaths
        {
            GamesFolder = gamesFolder,
            SteamRoot = string.IsNullOrWhiteSpace(steam) ? null : Path.GetFullPath(steam.Replace('/', '\\')),
            EpicManifests = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests"),
            RiotMetadata = Path.Combine(programData, "Riot Games", "Metadata"),
            Pcsx2Exe = File.Exists(pcsx2) ? pcsx2 : null,
            Ps2Folders = Directory.Exists(ps2) ? [ps2] : [],
        };
    }
}
