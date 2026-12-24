using System.Runtime.InteropServices;
using System.Security;
using System.Text.RegularExpressions;
using GameHub.Core.Detection;

namespace GameHub.Core;

/// <summary>Reads the top level of the work and document folders. Read-only, on demand only.</summary>
public static partial class ShelfScanner
{
    private static readonly string[] WorkExtensions = [".lnk", ".url", ".exe"];

    private static readonly string[] DocumentExtensions =
        [".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".jpg", ".jpeg", ".png", ".txt"];

    internal static bool IsWorkFile(string path) => HasExtension(path, WorkExtensions);

    internal static bool IsDocument(string path) => HasExtension(path, DocumentExtensions);

    private static bool HasExtension(string path, string[] allowed) =>
        allowed.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static ShelfScanResult Scan(HubSettings settings)
    {
        var items = new List<ShelfItem>();
        var errors = new List<string>();

        if (!string.IsNullOrWhiteSpace(settings.WorkFolder))
        {
            foreach (var file in Files(settings.WorkFolder, IsWorkFile, errors))
            {
                try { items.Add(WorkItem(file)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or ArgumentException)
                {
                    errors.Add($"No se pudo leer {file.Name}: {e.Message}");
                }
            }
        }

        foreach (var folder in settings.DocumentFolders)
            foreach (var file in Files(folder.Path, IsDocument, errors))
                items.Add(Item(file, ShelfSection.Documents, folder.Name));

        // The same folder listed twice keeps its first group.
        return new ShelfScanResult(items.DistinctBy(i => i.Id).ToList(), errors);
    }

    private static List<FileInfo> Files(string folder, Func<string, bool> wanted, List<string> errors)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                errors.Add($"No se encuentra la carpeta: {folder}");
                return [];
            }
            return new DirectoryInfo(folder).EnumerateFiles()
                .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0
                    && !f.Name.StartsWith("~$", StringComparison.Ordinal)
                    && !f.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
                    && wanted(f.Name))
                .ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            errors.Add($"No se pudo leer la carpeta {folder}: {e.Message}");
            return [];
        }
    }

    private static ShelfItem WorkItem(FileInfo file)
    {
        var item = Item(file, ShelfSection.Work, null);
        if (file.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
            return item with { IconSource = file.FullName };
        if (!file.Extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            return item;

        // Shell items (Store apps) have no file path, so they are never reported as missing.
        var target = ShortcutReader.ReadLnk(file.FullName).Target;
        if (!Path.IsPathFullyQualified(target)) return item;
        var isFile = File.Exists(target);
        return item with { IconSource = isFile ? target : null, Missing = !isFile && !Directory.Exists(target) };
    }

    private static ShelfItem Item(FileInfo file, ShelfSection section, string? group) => new()
    {
        Id = (section == ShelfSection.Work ? "work:" : "doc:") + file.FullName.ToLowerInvariant(),
        Title = TitleOf(file.Name),
        Section = section,
        Path = file.FullName,
        Group = group,
        Modified = file.LastWriteTimeUtc,
    };

    private static string TitleOf(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var title = name;
        foreach (var suffix in (string[])[" - Acceso directo", ".exe"])
            if (title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) title = title[..^suffix.Length];
        title = Whitespace().Replace(title.Replace('_', ' '), " ").Trim();
        return title.Length == 0 ? name : title;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
