using System.Runtime.InteropServices;
using System.Security;

namespace GameHub.Core.Detection;

/// <summary><paramref name="Used"/> says that the user keeps it at hand, on the taskbar or the desktop.</summary>
public sealed record FoundProgram(string Title, string Path, bool Used);

/// <summary>Programs to suggest for quick access, from the shortcuts Windows already has. Read-only.</summary>
public static class ProgramFinder
{
    private static readonly string[] Noise =
        ["uninstall", "desinstal", "readme", "leeme", "help", "ayuda", "manual", "documentation", "documentacion", "website", "sitio web", "release notes", "license", "licencia", "changelog", "desktop hub"];

    public static IReadOnlyList<FoundProgram> Find()
    {
        static string Of(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        return Find(
            [
                Path.Combine(Of(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"),
                Of(Environment.SpecialFolder.DesktopDirectory), Of(Environment.SpecialFolder.CommonDesktopDirectory),
            ],
            [Of(Environment.SpecialFolder.Programs), Of(Environment.SpecialFolder.CommonPrograms)]);
    }

    /// <param name="used">Folders whose shortcuts go first. Their subfolders are not read.</param>
    /// <param name="installed">Folders read with everything below them.</param>
    public static IReadOnlyList<FoundProgram> Find(IEnumerable<string> used, IEnumerable<string> installed)
    {
        var found = new List<FoundProgram>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Read(used, deep: false);
        Read(installed, deep: true);
        return found.OrderBy(p => !p.Used).ThenBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

        void Read(IEnumerable<string> folders, bool deep)
        {
            foreach (var folder in folders.Where(Directory.Exists))
                foreach (var file in Directory.EnumerateFiles(folder, "*.lnk", new EnumerationOptions { RecurseSubdirectories = deep, IgnoreInaccessible = true }))
                {
                    var title = Path.GetFileNameWithoutExtension(file).Replace(" - Acceso directo", "");
                    var plain = Library.Fold(title);
                    if (Noise.Any(plain.Contains) || !IsProgram(file) || !seen.Add(plain)) continue;
                    found.Add(new FoundProgram(title, file, !deep));
                }
        }
    }

    private static bool IsProgram(string file)
    {
        try
        {
            var target = ShortcutReader.ReadLnk(file).Target;
            // Store apps and Explorer have no path to look at.
            if (!Path.IsPathFullyQualified(target)) return true;
            return Path.GetExtension(target).ToLowerInvariant() is ".exe" or ".bat" or ".cmd" && File.Exists(target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or COMException or ArgumentException) { return false; }
    }
}
