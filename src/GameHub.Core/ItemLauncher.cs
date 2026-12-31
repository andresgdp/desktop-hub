using System.ComponentModel;
using System.Diagnostics;

namespace GameHub.Core;

public static class ItemLauncher
{
    private static string NotFound => L.T("No se encuentra el archivo. Puede que se haya movido o borrado.");

    /// <summary>Opens the item with its default program. Returns null on success, or a message for the user.</summary>
    public static string? Open(HubItem item)
    {
        // A full path only: the shell would also take web addresses or search PATH.
        if (SectionScanner.Normalize(item.Path) is null) return NotFound;

        if (!Directory.Exists(item.Path))
        {
            if (!File.Exists(item.Path)) return NotFound;
            if (!item.AddedByHand && !SectionScanner.IsListed(item.Path))
                return L.T("Este tipo de archivo no se puede abrir desde aquí.");
            // Opening a dead shortcut would make Windows show its own search dialog.
            if (item.Missing && Path.GetExtension(item.Path).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
                return L.T("El programa al que apunta este acceso directo ya no existe.");
        }

        return Start(new ProcessStartInfo(item.Path)
        {
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(item.Path) ?? "",
        });
    }

    /// <summary>Opens a folder in Explorer. Returns null on success, or a message for the user.</summary>
    public static string? OpenFolder(string folder) =>
        SectionScanner.Normalize(folder) is { } path && Directory.Exists(path)
            ? Start(new ProcessStartInfo(path) { UseShellExecute = true })
            : L.F($"No se encuentra la carpeta {folder}");

    /// <summary>Shows the item selected in Explorer. Returns null on success, or a message for the user.</summary>
    public static string? Reveal(HubItem item)
    {
        if (!File.Exists(item.Path) && !Directory.Exists(item.Path)) return NotFound;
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
            return L.T("Cancelaste el permiso de administrador, así que no se abrió.");
        }
        catch (Win32Exception e)
        {
            return L.F($"Windows no pudo abrirlo: {e.Message}");
        }
    }
}
