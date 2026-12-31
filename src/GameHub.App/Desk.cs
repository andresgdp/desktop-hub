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
    // Windows announces another window in front before it has finished moving them all.
    private readonly DispatcherTimer _settling = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
    private int _checks;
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
        Listen(true);
        _tray = new Tray(_marker.Handle, Search, TrayMenu);
        hub.Notified += told => Notice.Show(this, told);
        _edges.Tick += (_, _) => WatchEdges();
        _onForeground = (_, _, _, _, _, _, _) => { FollowDesktop(); (_calm, _checks) = (0, 0); _settling.Start(); foreach (var dock in _docks.Values) dock.LookBehind(); };
        _hook = Native.SetWinEventHook(EventForeground, EventForeground, 0, _onForeground, 0, 0, 0);
        _changes = new WallpaperWatch(() => _ = ChangeAsync());
        _settling.Tick += (_, _) => { FollowDesktop(); if (++_checks > 16) _settling.Stop(); };
        // Windows does not always announce "show desktop", so also look now and then.
        _watch.Tick += (_, _) =>
        {
            FollowDesktop();
            foreach (var dock in _docks.Values) dock.LookBehind();
            if (++_beats % 10 != 0) return;
            _changes.Follow();
            var source = LookForEngines();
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
    public Hub Hub { get; }
    public Pulse Pulse => _pulse;
    public bool ShowingDesktop { get; private set; }
    /// <summary>The monitor that a game or a film fills, if any: not even the bars that are always in view go over it.</summary>
    public Display? Filled { get; private set; }
    /// <summary>With the game to show, if any, and whether it is for its settings.</summary>
    public event Action<string?, bool>? LibraryRequested;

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
        _source = LookForEngines();
        _drift.Start();
        _edges.Start();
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

    /// <summary>What the bars take up of a place of the screen now. Both in pixels.</summary>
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
        _source = LookForEngines();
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
            foreach (var group in _docks.Values.GroupBy(d => d.Home.Bounds).ToList())
            {
                var shot = await Task.Run(() => Wallpaper.Take(new Int32Rect(group.Key.X, group.Key.Y, 1, 1)));
                if (turn != _change) return;
                foreach (var dock in group) dock.Compare(shot);
            }
        }
        finally { _looking = false; }
    }

    private async Task FollowWallpaperAsync()
    {
        if (_following || _engines.Count == 0) return;
        var docks = _docks.Values.Where(d => !d.Hushed && _engines.ContainsKey(d.Home.Bounds) && d.FollowsWallpaper).ToList();
        // Nothing moves, or nothing of it can be seen: looking once a second is enough.
        _live.Interval = TimeSpan.FromMilliseconds(docks.Count == 0 ? 1000 : 100);
        if (docks.Count == 0) return;
        _following = true;
        try
        {
            var turn = _change;
            foreach (var group in docks.GroupBy(d => d.Home.Bounds))
            {
                if (!_engines.TryGetValue(group.Key, out var engine)) continue;
                var here = group.ToList();
                var areas = here.ConvertAll(d => d.Around_());
                var seen = await Task.Run(() => Wallpaper.Follow(engine, group.Key, areas));
                if (turn != _change) return;
                for (var i = 0; i < here.Count && seen is not null; i++) here[i].FollowWallpaper(seen[i], areas[i]);
            }
        }
        finally { _following = false; }
    }

    // The windows in which the engine draws, by monitor.
    private Dictionary<Int32Rect, nint> _engines = [];

    /// <summary>Finds them again, and returns that of the main monitor.</summary>
    private nint LookForEngines()
    {
        _engines = Displays.All.Select(d => (d.Bounds, Window: Wallpaper.Source(d.Bounds))).Where(d => d.Window != 0).ToDictionary(d => d.Bounds, d => d.Window);
        return _engines.GetValueOrDefault(Displays.Primary.Bounds);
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
                    if (dock.Hushed || dock.Watches() is not { } look) continue;
                    any = true;
                    var covers = Cover.Count;
                    if (await Backdrop.LookAsync(look.Area, look.Pane, [.. _docks.Values.Select(d => d.Handle).Union(look.Above).Union(Cover.Copies)], look.Last, look.Blur) is not { } scene) continue;
                    // The copy of a bar that appeared meanwhile may be in the picture. The next look leaves it out.
                    if (covers != Cover.Count) continue;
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
    /// <param name="p">In pixels.</param>
    public DockWindow? HubAt(Point p, DockWindow? except) => _docks.Values.FirstOrDefault(d => d != except && d.Covers(p));
    /// <summary>In pixels.</summary>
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

    public void OpenLibrary(string? gameId = null) => LibraryRequested?.Invoke(gameId, false);
    public void OpenLibrarySettings() => LibraryRequested?.Invoke(null, true);

    public void Search() => (_docks.GetValueOrDefault("main") ?? _docks.Values.FirstOrDefault())?.BeginSearch();

    /// <summary>Opens the bar of a tab with that tab in view, until the user leaves it.</summary>
    public void Visit(HubSection section) => _docks.GetValueOrDefault(section.DockId)?.Visit(section.Id);

    /// <summary>What is written was changed from outside of its page.</summary>
    public void RenewPages()
    {
        foreach (var dock in _docks.Values) dock.RenewPage();
    }

    // ---- Shortcuts ----

    public static bool LibraryKeyWorks { get; private set; }
    public static bool SearchKeyWorks { get; private set; }

    /// <summary>Takes the shortcuts, or leaves them alone while another is being chosen.</summary>
    public void Listen(bool yes)
    {
        Native.UnregisterHotKey(_marker.Handle, LibraryKey);
        Native.UnregisterHotKey(_marker.Handle, SearchKey);
        if (!yes) return;
        SearchKeyWorks = Take(SearchKey, Hub.Settings.SearchKeys);
        LibraryKeyWorks = Take(LibraryKey, Hub.Settings.LibraryKeys);

        // None at all also works: it is what the user wanted.
        bool Take(int id, string keys) => Shortcut.Parse(keys) is not { } keysTo || Native.RegisterHotKey(_marker.Handle, id, keysTo.Modifiers | Native.MOD_NOREPEAT, keysTo.Code);
    }

    // ---- The way in when windows cover the bars ----

    private readonly Tray _tray;
    private readonly DispatcherTimer _edges = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
    private Point _restsAt;
    private long _restsSince, _leftAt;
    // It already answered to this visit to the edge.
    private bool _answered;
    private DockWindow? _called;

    private void TrayMenu()
    {
        var menu = Ui.Menu();
        menu.Item(L.T("Abrir la barra"), Search);
        menu.Item(L.T("Abrir la biblioteca de juegos"), () => OpenLibrary());
        menu.Line();
        menu.Item(L.T("Personalizar el hub…"), () => Personalize("main"));
        menu.Item(L.T("Configuración…"), Configure);
        menu.Line();
        menu.Item(L.T("Cerrar Desklean"), Application.Current.Shutdown);
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        Track(menu);
        menu.IsOpen = true;
    }

    /// <summary>
    /// The pointer resting against an edge of the screen brings forward the bar that is there under other windows. It has
    /// to rest: a tab of the browser or a scroll bar at that edge is reached and pressed in less time.
    /// </summary>
    private void WatchEdges()
    {
        var (at, now) = (Native.Cursor(), Environment.TickCount64);
        if (_called is { } dock)
        {
            // Once the pointer is on it, it closes by itself like any other time.
            if (dock.IsMouseOver || !_docks.ContainsValue(dock)) _called = null;
            else if (dock.Reaches(at)) _leftAt = now;
            else if (now - _leftAt > 500) { dock.Dismiss(); _called = null; }
            return;
        }
        if (Math.Abs(at.X - _restsAt.X) + Math.Abs(at.Y - _restsAt.Y) > 10 || Native.ButtonDown()) { (_restsAt, _restsSince) = (at, now); return; }
        if (now - _restsSince < 360 || !Hub.Settings.EdgeOpens) return;
        if (_docks.Values.FirstOrDefault(d => d.AtEdge(at)) is not { } there) { _answered = false; return; }
        if (_answered || !there.IsCovered) return;
        (_answered, _called, _leftAt) = (true, there, now);
        there.Reveal();
    }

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
        if (showing == ShowingDesktop && full == Filled)
        {
            foreach (var dock in _docks.Values) dock.Stay();
            return;
        }
        (ShowingDesktop, Filled) = (showing, full);
        foreach (var dock in _docks.Values) dock.Order();
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (_tray?.Hear(message, lParam) == true) { handled = true; return 0; }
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
                    Displays.Refresh();
                    _source = LookForEngines();
                    foreach (var dock in _docks.Values) { dock.Apply(); dock.Retake(); }
                });
                break;
        }
        return 0;
    }

    /// <summary>A still of the wallpaper behind a window, with the margin that the glass needs.</summary>
    /// <param name="dpi">How many pixels a unit of that window has.</param>
    public static Task<WallShot> ShootAsync(Rect window, double dpi)
    {
        window.Inflate(Glass.Margin_, Glass.Margin_);
        var area = new Int32Rect((int)Math.Round(window.X * dpi), (int)Math.Round(window.Y * dpi), (int)Math.Round(window.Width * dpi), (int)Math.Round(window.Height * dpi));
        return Task.Run(() => Wallpaper.Take(area));
    }

    public static Point LightAt(WallShot shot, double left, double top, double dpi) =>
        new((shot.Screen.X + shot.Light.X * shot.Screen.Width) / dpi - left, (shot.Screen.Y + shot.Light.Y * shot.Screen.Height) / dpi - top);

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
        _settling.Stop();
        _drift.Stop();
        _live.Stop();
        _edges.Stop();
        _tray.Dispose();
        _marker.Dispose();
    }
}
