using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace GameHub.Core.Detection;

public sealed record LinkShortcut(string Target, string Arguments, string WorkingDirectory, string? IconFile = null);

public sealed record UrlShortcut(string Url, string? IconFile);

public static class ShortcutReader
{
    private const int MaxChars = 4096;
    private const uint RawPath = 0x4;

    /// <summary>Reads a .lnk without resolving it, so a missing target never triggers a search or a dialog.</summary>
    public static LinkShortcut ReadLnk(string path)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            ((IPersistFile)link).Load(Path.GetFullPath(path), 0);
            var buffer = new StringBuilder(MaxChars);
            link.GetPath(buffer, buffer.Capacity, IntPtr.Zero, RawPath);
            var target = Expand(buffer.ToString());
            buffer.Clear();
            link.GetArguments(buffer, buffer.Capacity);
            var arguments = buffer.ToString();
            buffer.Clear();
            link.GetWorkingDirectory(buffer, buffer.Capacity);
            var directory = Expand(buffer.ToString());
            buffer.Clear();
            link.GetIconLocation(buffer, buffer.Capacity, out _);
            var icon = Expand(buffer.ToString());
            return new LinkShortcut(target, arguments, directory, icon.Length == 0 ? null : icon);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    public static UrlShortcut? ReadUrl(string path)
    {
        string? url = null, icon = null;
        var inSection = false;
        foreach (var raw in FileText.ReadShared(path).Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
                inSection = line.Equals("[InternetShortcut]", StringComparison.OrdinalIgnoreCase);
            else if (inSection && line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
                url = line[4..];
            else if (inSection && line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                icon = Expand(line[9..]);
        }
        return string.IsNullOrEmpty(url) ? null : new UrlShortcut(url, string.IsNullOrEmpty(icon) ? null : icon);
    }

    private static string Expand(string value) => Environment.ExpandEnvironmentVariables(value);

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    // Member order is the vtable order.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int count, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int count, out int index);
    }
}
