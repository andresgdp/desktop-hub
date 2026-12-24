using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// Everything that lives on the desktop: one bar per configuration, the shortcuts, and the watch that keeps
/// the bars visible when Windows shows the desktop.
/// </summary>
public sealed class Desk : IDisposable
{
    private const int LibraryKey = 1, SearchKey = 2;
    private const uint EventForeground = 3;
    private readonly Pulse _pulse;
    private readonly Dictionary<string, DockWindow> _docks = [];
    private readonly HwndSource _marker;
    private readonly Native.WinEventProc _onForeground;
    private readonly nint _hook;
    private readonly DispatcherTimer _watch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _tidy = new(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _wallpaper = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(6) };
    private ContextMenu? _menu;
    private Personalize? _panel;
    private int _tries, _beats;
    private nint _source;

    public Desk(Hub hub)
    {
        Current = this;
        Hub = hub;
        _pulse = new Pulse(hub);
        _marker = new HwndSource(new HwndSourceParameters("DesktopGameHub.Marker", 0, 0) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = (int)Native.WS_EX_TOOLWINDOW });
        Native.SetWindowPos(_marker.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        _marker.AddHook(OnMessage);
        const uint keys = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT;
        LibraryKeyWorks = Native.RegisterHotKey(_marker.Handle, LibraryKey, keys, 'G');
        SearchKeyWorks = Native.RegisterHotKey(_marker.Handle, SearchKey, keys, 0x20);
        _onForeground = (_, _, _, _, _, _, _) => FollowDesktop();
        _hook = Native.SetWinEventHook(EventForeground, EventForeground, 0, _onForeground, 0, 0, 0);
        // Windows does not always announce "show desktop", so also look now and then.
        _watch.Tick += (_, _) =>
        {
            FollowDesktop();
            if (++_beats % 10 != 0) return;
            var source = Wallpaper.Source();
            if (source == _source) return;
            // Another wallpaper: it needs a moment to draw its first picture.
            _source = source;
            _tries = 13;
            _wallpaper.Stop();
            _wallpaper.Start();
            RetakeAll();
        };
        _tidy.Tick += (_, _) => { _tidy.Stop(); GC.Collect(2, GCCollectionMode.Aggressive, true, true); };
        // At sign-in the bars are ready before Wallpaper Engine draws anything.
        _wallpaper.Tick += (_, _) =>
        {
            if (++_tries > 15) { _wallpaper.Stop(); return; }
            if (_tries >= 14 || !_docks.Values.All(d => d.SeesLiveWallpaper)) RetakeAll();
        };
    }

    public static Desk? Current { get; private set; }
    public static bool LibraryKeyWorks { get; private set; }
    public static bool SearchKeyWorks { get; private set; }
    public Hub Hub { get; }
    public Pulse Pulse => _pulse;
    public bool ShowingDesktop { get; private set; }
    public event Action<string?>? LibraryRequested;

    public void Start()
    {
        Hub.SettingsChanged += Sync;
        Sync();
        _pulse.Beat();
        _watch.Start();
        _wallpaper.Start();
    }

    private void RetakeAll()
    {
        foreach (var dock in _docks.Values) dock.Retake();
    }

    private void Sync()
    {
        var wanted = Hub.Settings.Docks.Where(d => Hub.Settings.Sections.Any(s => s.Visible && s.DockId == d.Id)).Select(d => d.Id).ToHashSet();
        foreach (var gone in _docks.Keys.Where(id => !wanted.Contains(id)).ToList())
        {
            _docks[gone].Close();
            _docks.Remove(gone);
        }
        foreach (var id in wanted)
        {
            if (_docks.TryGetValue(id, out var dock)) dock.Apply();
            else (_docks[id] = new DockWindow(this, id)).Prepare();
        }
    }

    public void OpenLibrary(string? gameId = null) => LibraryRequested?.Invoke(gameId);

    public void Search() => (_docks.GetValueOrDefault("main") ?? _docks.Values.FirstOrDefault())?.BeginSearch();

    public void Personalize(string dockId, string page = "lugar")
    {
        if (_panel is not null) { _panel.Go(dockId, page); _panel.Activate(); return; }
        _panel = new Personalize(this, dockId, page);
        _panel.Closed += (_, _) => _panel = null;
        _panel.Present();
    }

    public void Track(ContextMenu menu)
    {
        if (_menu is not null) _menu.IsOpen = false;
        _menu = menu;
        // The bars never take the focus, so Windows does not say when the user clicks on another program.
        // Taking it for the menu would close the menu; looking at the button while it is open is enough.
        var presses = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
        presses.Tick += (_, _) => { if (Native.PressedElsewhere()) menu.IsOpen = false; };
        menu.Opened += (_, _) => { Native.PressedElsewhere(); presses.Start(); }; // The first look forgets older clicks.
        menu.Closed += (_, _) => { presses.Stop(); if (_menu == menu) _menu = null; };
    }

    /// <summary>Hands memory back a moment after the last thing was closed.</summary>
    public void TidySoon()
    {
        _tidy.Stop();
        _tidy.Start();
    }

    /// <summary>
    /// "Show desktop" lifts the desktop over all windows. A hidden marker window that always stays at
    /// the bottom tells when that happens, even while the bars themselves are raised.
    /// </summary>
    private void FollowDesktop()
    {
        var showing = Native.DesktopCovers(_marker.Handle);
        if (showing == ShowingDesktop) return;
        ShowingDesktop = showing;
        foreach (var dock in _docks.Values) dock.Order();
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case Native.WM_HOTKEY when wParam == LibraryKey: OpenLibrary(); handled = true; break;
            case Native.WM_HOTKEY when wParam == SearchKey: Search(); handled = true; break;
            case Native.WM_DISPLAYCHANGE or Native.WM_SETTINGCHANGE:
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                {
                    foreach (var dock in _docks.Values) { dock.Apply(); dock.Retake(); }
                });
                break;
        }
        return 0;
    }

    /// <summary>A still of the wallpaper behind a window, with the margin that the glass needs.</summary>
    public static Task<WallShot> ShootAsync(Rect window)
    {
        var dpi = VisualTreeHelper.GetDpi(Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsLoaded) ?? (Visual)Current!._marker.RootVisual ?? new DrawingVisual()).DpiScaleX;
        window.Inflate(Glass.Margin_, Glass.Margin_);
        var area = new Int32Rect((int)Math.Round(window.X * dpi), (int)Math.Round(window.Y * dpi), (int)Math.Round(window.Width * dpi), (int)Math.Round(window.Height * dpi));
        return Task.Run(() => Wallpaper.Take(area));
    }

    public static Point LightAt(WallShot shot, double left, double top) =>
        new(shot.Light.X * SystemParameters.PrimaryScreenWidth - left, shot.Light.Y * SystemParameters.PrimaryScreenHeight - top);

    public static Color TintColor(GlassConfig look, WallShot shot, bool light)
    {
        if (look.Color == GlassColor.Custom)
        {
            try { if (ColorConverter.ConvertFromString(look.Custom) is Color own) return own; }
            catch (FormatException) { }
        }
        if (look.Color == GlassColor.Neutral) return light ? Color.FromRgb(240, 242, 245) : Color.FromRgb(15, 17, 19);
        double max = Math.Max((byte)1, Math.Max(shot.Tone.R, Math.Max(shot.Tone.G, shot.Tone.B)));
        byte Part(byte v) => (byte)(255 * (light ? 0.8 + 0.2 * v / max : 0.03 + 0.13 * v / max));
        return Color.FromRgb(Part(shot.Tone.R), Part(shot.Tone.G), Part(shot.Tone.B));
    }

    public void Dispose()
    {
        Native.UnregisterHotKey(_marker.Handle, LibraryKey);
        Native.UnregisterHotKey(_marker.Handle, SearchKey);
        Native.UnhookWinEvent(_hook);
        _watch.Stop();
        _marker.Dispose();
    }
}
