using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace GameHub.App;

/// <summary>
/// Tells at once when Wallpaper Engine changes the wallpaper: by the windows it creates or removes, and by the
/// file in which it notes the choice, for when it draws the new one in the same window. Costs nothing in between.
/// </summary>
internal sealed class WallpaperWatch : IDisposable
{
    private const uint Create = 0x8000, Hide = 0x8003;
    private readonly Action _changed;
    private readonly Native.WinEventProc _onWindow;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private FileSystemWatcher? _file;
    private nint _hook;
    private int _process;
    private string _chosen = "";

    public WallpaperWatch(Action changed)
    {
        _changed = changed;
        _onWindow = (_, _, window, item, _, _, _) =>
        {
            if (item == 0 && window != 0 && Wallpaper.IsEngine(window)) _changed();
        };
        Follow();
    }

    /// <summary>Finds the engine again if it has started, stopped or restarted.</summary>
    public void Follow()
    {
        var window = Wallpaper.AnySource();
        var process = 0;
        if (window != 0) GetWindowThreadProcessId(window, out process);
        if (process == _process || process == 0) return;
        Leave();
        _process = process;
        _hook = Native.SetWinEventHook(Create, Hide, 0, _onWindow, (uint)process, 0, 0);
        if (Folder(process) is not { } folder || !File.Exists(Path.Combine(folder, "config.json"))) return;
        _chosen = Chosen(folder) ?? "";
        _file = new FileSystemWatcher(folder, "config.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
        FileSystemEventHandler look = (_, _) => _ui.BeginInvoke(() =>
        {
            // The file also holds everything else the engine remembers.
            if (Chosen(folder) is not { } now || now == _chosen) return;
            _chosen = now;
            _changed();
        });
        _file.Changed += look;
        _file.Created += look;
        _file.Renamed += (s, e) => look(s, e);
        _file.EnableRaisingEvents = true;
    }

    /// <summary>The part of the settings that names the current wallpapers, or nothing if it is being written.</summary>
    private static string? Chosen(string folder)
    {
        try
        {
            using var stream = new FileStream(Path.Combine(folder, "config.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var text = new StreamReader(stream).ReadToEnd();
            var found = new StringBuilder();
            for (var at = 0; (at = text.IndexOf("\"selectedwallpapers\"", at, StringComparison.Ordinal)) >= 0;)
            {
                int start = text.IndexOf('{', at), depth = 0, end = start;
                if (start < 0) return null;
                do
                {
                    if (text[end] == '{') depth++;
                    else if (text[end] == '}') depth--;
                    end++;
                }
                while (depth > 0 && end < text.Length);
                if (depth > 0) return null;
                found.Append(text, start, end - start);
                at = end;
            }
            return found.Length == 0 ? null : found.ToString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? Folder(int process)
    {
        const uint limited = 0x1000;
        var handle = OpenProcess(limited, false, process);
        if (handle == 0) return null;
        var path = new StringBuilder(1024);
        var size = path.Capacity;
        var ok = QueryFullProcessImageName(handle, 0, path, ref size);
        CloseHandle(handle);
        return ok ? Path.GetDirectoryName(path.ToString()) : null;
    }

    private void Leave()
    {
        if (_hook != 0) Native.UnhookWinEvent(_hook);
        _file?.Dispose();
        (_hook, _file) = (0, null);
    }

    public void Dispose() => Leave();

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("kernel32.dll")] private static extern nint OpenProcess(uint access, bool inherit, int process);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder path, ref int size);
}
