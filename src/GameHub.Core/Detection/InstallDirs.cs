namespace GameHub.Core.Detection;

internal static class InstallDirs
{
    private static readonly HashSet<string> BuildFolders =
        new(["Binaries", "Win64", "x64", "bin", "Game"], StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> SharedFolderNames =
        new(["Program Files", "Program Files (x86)", "Archivos de programa", "Archivo de programas", "Common Files"],
            StringComparer.OrdinalIgnoreCase);

    /// <summary>Folder that belongs to this game alone, or null when it cannot be told apart from shared ones.</summary>
    public static string? FromExecutable(string exe, string gamesFolder)
    {
        if (!Path.IsPathFullyQualified(exe)) return null;
        var folder = Path.GetDirectoryName(Path.GetFullPath(exe));
        while (folder is not null && BuildFolders.Contains(Path.GetFileName(folder)))
            folder = Path.GetDirectoryName(folder);
        return folder is null || IsShared(folder, gamesFolder) ? null : folder;
    }

    private static bool IsShared(string folder, string gamesFolder)
    {
        folder = Path.TrimEndingDirectorySeparator(folder);
        var root = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(folder) ?? "");
        if (Same(folder, root)) return true;

        var name = Path.GetFileName(folder);
        if (SharedFolderNames.Contains(name)) return true;
        var parent = Path.TrimEndingDirectorySeparator(Path.GetDirectoryName(folder) ?? "");
        if (Same(parent, root) && name.Equals("Games", StringComparison.OrdinalIgnoreCase)) return true;

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] shared =
        [
            gamesFolder,
            profile,
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            local,
            Path.Combine(local, "Programs"),
            Path.Combine(profile, "Downloads"),
        ];
        return shared.Any(s => s.Length > 0 && Same(folder, Path.TrimEndingDirectorySeparator(Path.GetFullPath(s))));
    }

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}
