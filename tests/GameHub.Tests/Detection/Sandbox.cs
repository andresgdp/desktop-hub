using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using GameHub.Core;

namespace GameHub.Tests.Detection;

/// <summary>Temporary folder tree with synthetic fixtures.</summary>
internal sealed class Sandbox : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("gamehub-detect-").FullName;
    public string Games { get; }

    public Sandbox() => Games = Folder("Games Folder");

    public DetectionPaths Paths => new()
    {
        GamesFolder = Games,
        SteamRoot = At("Steam"),
        EpicManifests = At("Manifests"),
        RiotMetadata = At("Metadata"),
    };

    public string At(string relative) => Path.Combine(Root, relative);

    public string Folder(string relative) => Directory.CreateDirectory(At(relative)).FullName;

    public string File(string relative, string content = "")
    {
        var path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    public string Url(string name, string url, string? icon = null) =>
        File($@"Games Folder\{name}.url", $"[InternetShortcut]\r\nURL={url}\r\n" + (icon is null ? "" : $"IconFile={icon}\r\n"));

    public string Lnk(string name, string target, string arguments = "", string? icon = null)
    {
        var path = Path.Combine(Games, name + ".lnk");
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetArguments(arguments);
        if (icon is not null) link.SetIconLocation(icon, 0);
        // Save under an ASCII name first to keep unicode handling in the reader under test.
        ((IPersistFile)link).Save(path, true);
        Marshal.FinalReleaseComObject(link);
        return path;
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, true); }
        catch (IOException) { }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath(IntPtr file, int count, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription(IntPtr name, int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory(IntPtr dir, int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments(IntPtr args, int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation(IntPtr path, int count, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
