using System.Runtime.InteropServices;
using System.Security;
using System.Text.RegularExpressions;
using GameHub.Core.Detection;

namespace GameHub.Core;

/// <summary>Reads the folders and paths of the item sections. Read-only, on demand only.</summary>
public static partial class SectionScanner
{
    private static readonly string[] PageExtensions =
        [".pdf", ".doc", ".docx", ".txt", ".xls", ".xlsx", ".ppt", ".pptx", ".jpg", ".jpeg", ".png"];

    // Types that need no extension to be recognised. The rest show it, or a program and its settings would have one name.
    private static readonly string[] KnownExtensions =
        [".lnk", ".url", ".exe", ".bat", ".cmd", ".ai", ".psd", ".zip", ".rar", ".mp4", ".mp3", ".csv", ".html"];

    /// <summary>A section shows everything there is in its folder, except what Office and Windows leave there for themselves.</summary>
    internal static bool IsListed(string path) => Path.GetFileName(path) is var name
        && !name.StartsWith("~$", StringComparison.Ordinal) && !name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);

    private static bool HasExtension(string path, string[] allowed) =>
        allowed.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    internal static string IdOf(string path) => "item:" + path.ToLowerInvariant();

    /// <summary>One spelling per path. Null for anything that is not a full path.</summary>
    internal static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    public static ScanItems Scan(IEnumerable<HubSection> sections)
    {
        var items = new List<HubItem>();
        var errors = new List<string>();

        foreach (var section in sections.Where(s => s.Kind == SectionKind.Items))
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // By hand goes first so a path that is also in a folder counts as added by hand.
            foreach (var entry in section.Items)
            {
                if (Normalize(entry) is not { } path) errors.Add(L.F($"Ruta no válida: {entry}"));
                else if (seen.Add(path)) Add(path, section, byHand: true);
            }

            var removed = section.Removed.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var folder in section.Folders)
                foreach (var path in Entries(folder, section.ShowFolders, errors))
                    if (!removed.Contains(path) && seen.Add(path)) Add(path, section, byHand: false);
        }

        return new ScanItems(items, errors);

        void Add(string path, HubSection section, bool byHand)
        {
            try { items.Add(Read(path, section.Id, byHand)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or COMException or ArgumentException)
            {
                errors.Add(L.F($"No se pudo leer {Path.GetFileName(path)}: {e.Message}"));
                // What the user put there stays visible even when it cannot be inspected.
                if (byHand) items.Add(Bare(path, section.Id) with { AddedByHand = true });
            }
        }
    }

    private static List<string> Entries(string folder, bool folders, List<string> errors)
    {
        try
        {
            if (Normalize(folder) is null || !Directory.Exists(folder))
            {
                errors.Add(L.F($"No se encuentra la carpeta: {folder}"));
                return [];
            }
            return new DirectoryInfo(Path.GetFullPath(folder)).EnumerateFileSystemInfos()
                .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0
                    && (f is DirectoryInfo ? folders : IsListed(f.Name)))
                .Select(f => f.FullName)
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            errors.Add(L.F($"No se pudo leer la carpeta {folder}: {e.Message}"));
            return [];
        }
    }

    private static HubItem Bare(string path, string sectionId) => new()
    {
        Id = IdOf(path),
        Title = TitleOf(path, isFolder: false),
        SectionId = sectionId,
        Path = path,
        Look = HasExtension(path, PageExtensions) ? ItemLook.Page : ItemLook.Icon,
    };

    private static HubItem Read(string path, string sectionId, bool byHand)
    {
        var item = Bare(path, sectionId) with { AddedByHand = byHand };
        if (Directory.Exists(path))
            return item with
            {
                Title = TitleOf(path, isFolder: true),
                IsFolder = true,
                Look = ItemLook.Icon,
                Modified = Directory.GetLastWriteTimeUtc(path),
            };
        if (!File.Exists(path)) return item with { Missing = true };

        item = item with { Modified = File.GetLastWriteTimeUtc(path) };
        if (HasExtension(path, [".exe"])) return item with { IconSource = path };
        if (!HasExtension(path, [".lnk"])) return item;

        // Shell items (Store apps) have no file path, so they are never reported as missing.
        var link = ShortcutReader.ReadLnk(path);
        var hasTarget = Path.IsPathFullyQualified(link.Target);
        var isFile = hasTarget && File.Exists(link.Target);
        return item with
        {
            IconSource = File.Exists(link.IconFile) ? link.IconFile : isFile ? link.Target : null,
            Missing = hasTarget && !isFile && !Directory.Exists(link.Target),
        };
    }

    private static string TitleOf(string path, bool isFolder)
    {
        var name = isFolder || !HasExtension(path, PageExtensions) && !HasExtension(path, KnownExtensions) ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path);
        var title = name;
        foreach (var suffix in (string[])[" - Acceso directo", ".exe"])
            if (title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) title = title[..^suffix.Length];
        title = Whitespace().Replace(title.Replace('_', ' '), " ").Trim();
        if (title.Length > 0) return title;
        // A drive root has no file name, and ".gitignore" has nothing before its extension.
        if (name.Length > 0) return name;
        var file = Path.GetFileName(path);
        return file.Length > 0 ? file : path;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
