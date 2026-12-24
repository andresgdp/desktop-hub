using System.ComponentModel;
using System.Diagnostics;

namespace GameHub.Core;

public static class ShelfLauncher
{
    private const string NotFound = "No se encuentra el archivo. Puede que se haya movido o borrado.";

    /// <summary>Opens the item with its default program. Returns null on success, or a message for the user.</summary>
    public static string? Open(ShelfItem item)
    {
        var allowed = item.Section == ShelfSection.Documents
            ? ShelfScanner.IsDocument(item.Path)
            : ShelfScanner.IsWorkFile(item.Path);
        if (!allowed) return "Este tipo de archivo no se puede abrir desde aquí.";
        if (!File.Exists(item.Path)) return NotFound;
        // Opening a dead shortcut would make Windows show its own search dialog.
        if (item.Missing) return "El programa al que apunta este acceso directo ya no existe.";

        return Start(new ProcessStartInfo(item.Path)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(item.Path) ?? "",
        });
    }

    /// <summary>Shows the file selected in Explorer. Returns null on success, or a message for the user.</summary>
    public static string? Reveal(ShelfItem item)
    {
        if (!File.Exists(item.Path)) return NotFound;
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        return Start(new ProcessStartInfo(explorer, RevealArguments(item.Path)));
    }

    /// <summary>
    /// Explorer only understands the quotes around the path, not around the whole argument as ArgumentList
    /// would write them. Windows file names cannot contain quotes, so this cannot be broken out of.
    /// </summary>
    public static string RevealArguments(string path) => path.Contains('"')
        ? throw new ArgumentException("A file path cannot contain quotes.", nameof(path))
        : $"/select,\"{path}\"";

    private static string? Start(ProcessStartInfo info)
    {
        try
        {
            using var process = Process.Start(info);
            return null;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            return "Cancelaste el permiso de administrador, así que no se abrió.";
        }
        catch (Win32Exception e)
        {
            return $"Windows no pudo abrirlo: {e.Message}";
        }
    }
}
