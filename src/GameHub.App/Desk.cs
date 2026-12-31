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
    // Looks at the wallpaper more often at first, then once a minute, to learn behind which bars it moves.
    private readonly DispatcherTimer _drift = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(5) };
    // Over a moving wallpaper the bent edge moves with it.
    private readonly DispatcherTimer _live = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
    private bool _following;
    private int _looks;
    private bool _looking;
    private ContextMenu? _menu;
    private Personalize? _panel;
    private Configuration? _configuration;
    private WelcomeGuide? _guide;
    private int _tries, _beats;
    private nint _source;
    private int _change;
    private readonly WallpaperWatch _changes;

    public Desk(Hub hub)
    {
        Current = this;
        Hub = hub;
        _pulse = new Pulse(hub);
        _marker = new HwndSource(new HwndSourceParameters("Desklean.Marker", 0, 0) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = (int)Native.WS_EX_TOOLWINDOW });
        Native.SetWindowPos(_marker.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        _marker.AddHook(OnMessage);
        const uint keys = Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT;
        LibraryKeyWorks = Native.RegisterHotKey(_marker.Handle, LibraryKey, keys, 'G');
        SearchKeyWorks = Native.RegisterHotKey(_marker.Handle, SearchKey, keys, 0x20);
        _onForeground = (_, _, _, _, _, _, _) => { FollowDesktop(); _calm = 0; foreach (var dock in _docks.Values) dock.LookBehind(); };
        _hook = Native.SetWinEventHook(EventForeground, EventForeground, 0, _onForeground, 0, 0, 0);
        _changes = new WallpaperWatch(() => _ = ChangeAsync());
        // Windows does not always announce "show desktop", so also look now and then.
        _watch.Tick += (_, _) =>
        {
            FollowDesktop();
            foreach (var dock in _docks.Values) dock.LookBehind();
            if (++_beats % 10 != 0) return;
            _changes.Follow();
            var source = Wallpaper.Source();
            if (source == _source) return;
            // The announcement was missed.
            _ = ChangeAsync();
        };
        _tidy.Tick += (_, _) => { _tidy.Stop(); GC.Collect(2, GCCollectionMode.Aggressive, true, true); };
        // The first seconds are left out: the wallpaper may still be loading and the stills are renewed anyway.
        _drift.Tick += (_, _) =>
        {
            if (++_looks > 15) _drift.Stop();
            else if (_looks > 3) _ = LookForDriftAsync();
        };
        _pulse.Changed += () => { if (_looks > 15) _ = LookForDriftAsync(); };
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
    /// <summary>A game or a film fills the screen: not even the bars that are always in view go over it.</summary>
    public bool FullScreen { get; private set; }
    public event Action<string?>? LibraryRequested;

    public void Start()
    {
        Hub.SettingsChanged += Sync;
        Sync();
        _pulse.Beat();
        _watch.Start();
        _wallpaper.Start();
        _live.Tick += (_, _) => _ = FollowWallpaperAsync();
        _live.Start();
        // Otherwise the first look would take the current wallpaper for a new one.
        _source = Wallpaper.Source();
        _drift.Start();
    }

    public event Action? WallpaperChanged;
    /// <summary>Window of the library while it is open. The bars stay under it.</summary>
    public nint Library { get; private set; }
    private nint _front;
    /// <summary>What the bars stay under: the library or, without it, the window with options that is in use.</summary>
    public nint Front => Library != 0 ? Library : _front;

    /// <summary>A window with options is in use, or no longer. Bars that are always on top would hide it otherwise.</summary>
    public void Raise(nint window, bool yes)
    {
        if (!yes && _front != window) return;
        _front = yes ? window : 0;
        foreach (var dock in _docks.Values) dock.Order();
    }

    /// <summary>What the bars take up of a place of the screen now.</summary>
    public double Taken(Rect place) => _docks.Values.Select(d => Rect.Intersect(d.Shape, place)).Where(r => !r.IsEmpty).Sum(r => r.Width * r.Height);
    public bool IsDock(nint window) => _docks.Values.Any(d => d.Handle == window);

    public void Under(nint library)
    {
        Library = library;
        foreach (var dock in _docks.Values) dock.Order();
    }

    /// <summary>
    /// From the first sign of another wallpaper until it has drawn a steady picture, the bars show the live desktop only.
    /// </summary>
    private async Task ChangeAsync()
    {
        var turn = ++_change;
        foreach (var dock in _docks.Values) dock.Doubt();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        WallShot? last = null;
        while (clock.ElapsedMilliseconds < 3000)
        {
            await Task.Delay(90);
            if (turn != _change) return;
            var shot = await Task.Run(() => Wallpaper.Take(new Int32Rect(0, 0, 1, 1)));
            if (turn != _change) return;
            // While the engine has a window but no picture in it, what was taken is the wallpaper of Windows.
            var steady = (shot.Live || Wallpaper.Source() == 0) && last is not null && last.Live == shot.Live && last.Distance(shot) < 2.5;
            last = shot;
            if (steady && clock.ElapsedMilliseconds > 350) break;
        }
        _source = Wallpaper.Source();
        foreach (var dock in _docks.Values) dock.Wear();
        WallpaperChanged?.Invoke();
        // Some wallpapers fade in slowly or load late.
        _tries = 13;
        _wallpaper.Stop();
        _wallpaper.Start();
        _looks = 0;
        _drift.Stop();
        _drift.Start();
    }

    /// <summary>Tells the bars what the wallpaper looks like now, so that none keeps an edge that no longer matches it.</summary>
    private async Task LookForDriftAsync()
    {
        if (_looking || !_docks.Values.Any(d => d.UsesStill)) return;
        _looking = true;
        var turn = _change;
        try
        {
            var shot = await Task.Run(() => Wallpaper.Take(new Int32Rect(0, 0, 1, 1)));
            if (turn != _change) return;
            foreach (var dock in _docks.Values) dock.Compare(shot);
        }
        finally { _looking = false; }
    }

    private async Task FollowWallpaperAsync()
    {
        if (_following || FullScreen || _source == 0) return;
        var docks = _docks.Values.Where(d => d.FollowsWallpaper).ToList();
        // Nothing moves, or nothing of it can be seen: looking once a second is enough.
        _live.Interval = TimeSpan.FromMilliseconds(docks.Count == 0 ? 1000 : 100);
        if (docks.Count == 0) return;
        _following = true;
        try
        {
            var (turn, engine) = (_change, _source);
            var areas = docks.ConvertAll(d => d.Around_());
            var seen = await Task.Run(() => Wallpaper.Follow(engine, areas));
            if (seen is null || turn != _change) return;
            for (var i = 0; i < docks.Count; i++) docks[i].FollowWallpaper(seen[i], areas[i]);
        }
        finally { _following = false; }
    }

    private bool _watching;
    private int _calm;

    /// <summary>
    /// Draws in the glass the windows of other programs behind the bars. It looks often while they move and little when
    /// they rest, and stops when there is none.
    /// </summary>
    public async void WatchWindows()
    {
        _calm = 0;
        if (_watching) return;
        _watching = true;
        try
        {
            while (true)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var (any, moved) = (false, false);
                foreach (var dock in _docks.Values.ToList())
                {
                    if (FullScreen || dock.Watches() is not { } look) continue;
                    any = true;
                    if (await Backdrop.LookAsync(look.Area, look.Pane, [.. _docks.Values.Select(d => d.Handle).Union(look.Above)], look.Last, look.Blur) is not { } scene) continue;
                    moved |= scene.Image is not null;
                    dock.See(scene, look.Area);
                }
                if (!any && !_docks.Values.Any(d => d.HasWindowsBehind)) return;
                _calm = moved ? 0 : _calm + 1;
                // Without the live glass, it only looks to choose the ink.
                var wait = !any || !Hub.Settings.GlassOverWindows ? 1000 : _calm > 40 ? 500 : _calm > 8 ? 250 : 66;
                // Whoever needs it at once sets the calm back to zero.
                var calm = _calm;
                do await Task.Delay((int)Math.Clamp(wait - clock.ElapsedMilliseconds, 15, 60));
                while (clock.ElapsedMilliseconds < wait && _calm >= calm);
            }
        }
        finally { _watching = false; }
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
            else { (_docks[id] = new DockWindow(this, id)).Prepare(); if (IsArranging) _docks[id].Arranging(true); }
        }
    }

    // ---- Arranging ----

    public bool IsArranging { get; private set; }
    /// <summary>A bar was moved, joined or taken apart with the mouse.</summary>
    public event Action? Moved;
    public void TellMoved() => Moved?.Invoke();
    public DockWindow? HubAt(Point p, DockWindow? except) => _docks.Values.FirstOrDefault(d => d != except && d.Covers(p));
    public Rect? WhereIs(string dockId) => _docks.TryGetValue(dockId, out var dock) ? dock.Shape : null;
    public DockWindow? Bar(string dockId) => _docks.GetValueOrDefault(dockId);
    public void Peek(string dockId) => _docks.GetValueOrDefault(dockId)?.Peek();

    /// <summary>The bar that was touched last while arranging them.</summary>
    public void Choose(string dockId)
    {
        foreach (var dock in _docks.Values) dock.Mark(dock.Id == dockId);
        _panel?.Point(dockId);
    }

    /// <summary>Brings all the bars forward to be moved with the mouse, until the user says it is done.</summary>
    public void Arrange()
    {
        if (IsArranging) return;
        IsArranging = true;
        _panel?.Hide();
        _configuration?.Close();
        foreach (var dock in _docks.Values) dock.Arranging(true);
        var note = new ArrangeNote(this);
        note.Closed += (_, _) =>
        {
            IsArranging = false;
            foreach (var dock in _docks.Values) dock.Arranging(false);
            if (_panel is null) return;
            _panel.Show();
            _panel.Activate();
        };
        note.Present();
    }

    public void OpenLibrary(string? gameId = null) => LibraryRequested?.Invoke(gameId);

    public void Search() => (_docks.GetValueOrDefault("main") ?? _docks.Values.FirstOrDefault())?.BeginSearch();

    public void Personalize(string dockId, string page = "lugar")
    {
        if (_panel is not null) { _panel.Go(dockId, page); _panel.Activate(); return; }
        _configuration?.Close();
        _panel = new Personalize(this, dockId, page);
        _panel.Closed += (_, _) => _panel = null;
        _panel.Present();
    }

    /// <summary>Only one of both windows at a time: they are for different things and would cover each other.</summary>
    public void Configure()
    {
        if (_configuration is not null) { _configuration.Activate(); return; }
        _panel?.Close();
        _configuration = new Configuration(this);
        _configuration.Closed += (_, _) => _configuration = null;
        _configuration.Present();
    }

    public void Welcome()
    {
        if (_guide is not null) { _guide.Activate(); return; }
        _guide = new WelcomeGuide(this);
        _guide.Closed += (_, _) => _guide = null;
        _guide.Present();
    }

    /// <summary>Changes the language. What is on screen is made again, so that nothing keeps the old one.</summary>
    public void Speak(string language)
    {
        foreach (var dock in _docks.Values) dock.Close();
        _docks.Clear();
        Hub.Speak(language);
        if (_guide is { } guide) { guide.Close(); Welcome(); }
        _panel?.Close();
        if (_configuration is null) return;
        _configuration.Close();
        Configure();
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
        var full = Native.FullScreen();
        if (showing == ShowingDesktop && full == FullScreen) return;
        (ShowingDesktop, FullScreen) = (showing, full);
        foreach (var dock in _docks.Values) dock.Order();
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case Native.WM_HOTKEY when wParam == LibraryKey: OpenLibrary(); handled = true; break;
            case Native.WM_HOTKEY when wParam == SearchKey: Search(); handled = true; break;
            case Native.WM_SETTINGCHANGE when wParam == 0x14: // Windows has another wallpaper.
                _ = ChangeAsync();
                break;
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

    public static Color? Parse(string hex)
    {
        try { return ColorConverter.ConvertFromString(hex) as Color?; }
        catch (FormatException) { return null; }
    }

    public static Color TintColor(GlassConfig look, WallShot shot, bool light)
    {
        if (look.Color == GlassColor.Custom)
        {
            if (Parse(look.Custom) is { } own) return own;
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
        _changes.Dispose();
        _watch.Stop();
        _drift.Stop();
        _live.Stop();
        _marker.Dispose();
    }
}
