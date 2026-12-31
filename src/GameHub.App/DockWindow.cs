using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GameHub.Core;

namespace GameHub.App;

/// <summary>One thing in the tray.</summary>
public sealed record Tile(string Title, string Detail, HubGame? Game = null, HubItem? Item = null, string? Glyph = null, Action? Act = null);

/// <summary>
/// A bar of glass on the wallpaper. At rest it only shows its widgets; under the pointer it divides into a
/// tray with the things of one section and a selector to change section or search.
/// </summary>
public sealed partial class DockWindow : Window
{
    // Room around the glass for its shadow, and the distance between its two halves.
    private const double Pad = 48, Join = 14, Step = 80;
    private const string SearchId = "?";

    private readonly Desk _desk;
    private readonly Hub _hub;
    private readonly string _id;
    private readonly Glass _glass = new();
    private readonly Canvas _root = new();
    private readonly Border _hit = new() { Background = Ui.Brush(Color.FromArgb(1, 0, 0, 0)) };
    private readonly Border _rest = new() { IsHitTestVisible = false };
    private readonly Canvas _tray = new() { ClipToBounds = true };
    private readonly Canvas _sheet = new();
    private readonly TranslateTransform _scroll = new();
    // A short pill that says where one is among all there is. It shows while that changes and then leaves.
    private readonly Canvas _thumb = new() { IsHitTestVisible = false };
    private readonly Border _track = new(), _spot = new();
    private readonly DispatcherTimer _glimpse = new() { Interval = TimeSpan.FromMilliseconds(1300) };
    private readonly Flow _flow;
    private readonly TextBlock _caption = Ui.Words("", 15, weight: FontWeights.Medium);
    private readonly Grid _selector = new();
    private readonly TextBox _box = new() { Style = Ui.Look("BareBox") };
    private readonly DispatcherTimer _hover = new(), _after = new() { Interval = TimeSpan.FromMilliseconds(280) }, _message = new() { Interval = TimeSpan.FromSeconds(3.5) };
    private readonly Dictionary<int, FrameworkElement> _made = [];

    private TextBlock? _hint;
    private nint _handle;
    private WallShot? _shot, _dressed;
    private double _dressedBlur = -1;
    private DateTime _takenAt;
    private bool _doubt, _over;
    // The wallpaper moves behind this bar, so a still of it would soon leave a darker or lighter ring at the edge.
    private bool _drifts;
    // The still is of the wallpaper that was there before.
    private bool _former;
    private bool _pinned;
    private bool _onTop;
    // The user is taking the bar somewhere else.
    private bool _carried;
    // How bright the pane ends up, 0 to 1.
    private double _lit;
    // Pinned and with nobody using it, the bar shows only its tray.
    private bool _bare;
    private bool _sizing;
    // It was just let go: see Land.
    private bool _landing;
    // The window has the largest size, for the time an edge is dragged.
    private bool _sized;
    // A pinned tray wider than tall scrolls sideways: its tiles fill one column after another.
    private bool _sideways;
    // The window has another size or place, and the still is that of the former one.
    private bool _moved;
    private readonly List<(Border Grip, int X, int Y)> _grips = [];
    // A board or a list in the tray, and whether the keyboard is writing on it.
    private BarPage? _page;
    private bool _writing;
    // The keyboard is here only for shortcuts: unlike writing, it does not keep the bar open.
    private bool _hearing;
    private bool _open, _wanted, _searching, _dragging, _light, _ordering, _retake = true;
    private int _held, _dress, _first, _selected = -1, _columns = 1, _lines = 1, _wheel;
    private string _section = "";
    private List<Tile> _tiles = [];
    // While a tile is dragged over its own tray: where it was and where it would go. -1 when it cannot be sorted.
    private int _from = -1, _to = -1;
    private long _turnAt;
    private bool _stale;
    private CellSize _cell;
    private Blob _a, _b;

    private readonly record struct CellSize(double W, double H, double GapX, double GapY, bool Named);

    public DockWindow(Desk desk, string id)
    {
        (_desk, _hub, _id) = (desk, desk.Hub, id);
        (WindowStyle, AllowsTransparency, Background, ResizeMode, ShowInTaskbar, ShowActivated, Title) = (WindowStyle.None, true, null, ResizeMode.NoResize, false, false, "Desklean");
        AllowDrop = true;
        this.Speaking();
        Ui.Tone(Resources, false);
        _sheet.RenderTransform = _scroll;
        _tray.Children.Add(_sheet);
        _track.Paint(Border.BackgroundProperty, "GlassFill2");
        _spot.Paint(Border.BackgroundProperty, "GlassInk");
        _thumb.Children.Add(_track);
        _thumb.Children.Add(_spot);
        _glimpse.Tick += (_, _) => { _glimpse.Stop(); Ui.Fade(_thumb, 0, 420, 0, Animated); };
        _flow = new Flow(_tray, _scroll, () => _dragging || !IsMouseOver ? null : Mouse.GetPosition(_tray) is var p && new Rect(0, 0, _tray.Width, _tray.Height).Contains(p) ? p : null);
        _flow.Moved += at =>
        {
            var first = Math.Clamp((int)Math.Floor(at / LineStep + 0.02), 0, Math.Max(0, TotalLines - Shown));
            if (first != _first) Passed(first);
            _first = first;
            Make(animate: false, 0);
            PlaceThumb(_a.Bounds);
            Glimpse();
        };
        (_caption.TextAlignment, _caption.TextTrimming, _caption.IsHitTestVisible) = (TextAlignment.Center, TextTrimming.CharacterEllipsis, false);
        AutomationProperties.SetLiveSetting(_caption, AutomationLiveSetting.Polite);
        foreach (var e in new UIElement[] { _glass, _hit, _rest, _tray, _thumb, _caption, _selector, _veil }) _root.Children.Add(e);
        Panel.SetZIndex(_veil, 5);
        Mark(chosen: false);
        foreach (var e in new UIElement[] { _tray, _thumb, _caption, _selector }) { e.Opacity = 0; e.Visibility = Visibility.Hidden; }
        MakeGrips();
        Content = _root;
        AutomationProperties.SetName(_box, L.T("Buscar en todo"));

        MouseMove += (_, e) =>
        {
            var at = e.GetPosition(_root);
            Follow(InZone(at));
            _glass.Shine(at);
            if (Flows) _flow.Wake();
        };
        MouseEnter += (_, _) => Sounds.Ready();
        MouseLeave += (_, _) => { if (!_carried) _quiet = false; Follow(false); _glass.Shine(null); if (Flows) _flow.Wake(); };
        _hover.Tick += (_, _) => { if (!_wanted && _page?.Busy == true) return; _hover.Stop(); if (_held == 0 && !_searching && !_writing && !_dragging && !_sizing && !_carried) { SetOpen(_wanted); if (_pinned) Stack(); } };
        _after.Tick += (_, _) => Settle();
        _message.Tick += (_, _) => { _message.Stop(); Describe(); };
        Grab(_hit, () => SetOpen(true));
        Grab(_veil, () => _desk.Choose(_id));
        MouseRightButtonUp += (_, e) => { if (!e.Handled) BarMenu(); };
        PreviewMouseWheel += (_, e) => { if (_page is not null) return; OnWheel(-e.Delta); e.Handled = true; };
        PreviewKeyDown += OnKey;
        _box.TextChanged += (_, _) => { if (_hint is not null) _hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; if (_searching) { _first = 0; Fill(animate: false); } };
        Deactivated += (_, _) => { if (_held > 0) return; if (_searching) EndSearch(close: true); if (_writing) { StopWriting(); Follow(IsMouseOver, force: true); } else StopWriting(); };
        DragEnter += OnDrag;
        DragOver += OnDrag;
        DragLeave += (_, _) => { if (!_dragging) Follow(false); };
        Drop += OnDrop;

        _hub.GamesChanged += Reload;
        _hub.ItemsChanged += Reload;
        _hub.RunningChanged += Describe;
        _desk.Pulse.Changed += OnPulse;
    }

    private DockConfig Config => _hub.Settings.Docks.FirstOrDefault(d => d.Id == _id) ?? new DockConfig { Id = _id };
    private double S => Config.Size / 100;
    /// <summary>Scale of what the bar holds, which can be a little larger or smaller than the rest of it.</summary>
    private double T => S * Config.Things / 100;
    /// <summary>With more things than this at first sight, their names are shown.</summary>
    private int Usual => _hub.Settings.Columns * _hub.Settings.Rows;
    private bool Finding => _searching && _box.Text.Trim().Length > 0;
    private bool Upright => Config.Edge is DockEdge.Left or DockEdge.Right;
    private bool Animated => _hub.Settings.Animations;
    private List<HubSection> Sections => _hub.Settings.Sections.Where(s => s.Visible && s.DockId == _id).ToList();
    private HubSection? Current => _section == SearchId ? null : _hub.Section(_section);
    /// <summary>Something is being done in the bar, so it goes over the windows even if it is pinned.</summary>
    private bool Attended => _wanted || _searching || _writing || _dragging || _sizing || _carried || _held > 0;
    /// <summary>A frosted pane is all still, without a clear centre to differ from.</summary>
    private bool Clear => Look.Blur < 6;
    /// <summary>The glass the user chose, or fog in its place where clear glass would let the windows under it get mixed up with the bar.</summary>
    private GlassConfig Look => _hub.Settings.Glass is var chosen && Config.OnTop && chosen.TooClear ? chosen.Foggy() : chosen;
    /// <summary>The wallpaper moves behind this bar and somebody can see it.</summary>
    public bool FollowsWallpaper => _drifts && !OverWindows && Look.Follows && !_doubt && !_moved && !_sizing && !_carried && IsVisible && !Native.Hidden(_handle, Pixels(_a.Bounds));

    /// <summary>The window with the margin that the glass needs, in pixels.</summary>
    public Int32Rect Around_()
    {
        var area = new Rect(0, 0, Width, Height);
        area.Inflate(Glass.Margin_, Glass.Margin_);
        return Pixels(area);
    }

    public void FollowWallpaper(BitmapSource wall, Int32Rect area)
    {
        // It may have moved while the picture was taken.
        if (_handle != 0 && !_moved && area == Around_()) _glass.Follow(wall);
    }

    public bool UsesStill => Clear && !_drifts && !_doubt && _shot is not null;
    public bool SeesLiveWallpaper => _shot?.Live == true;

    public void Prepare()
    {
        _handle = new WindowInteropHelper(this).EnsureHandle();
        var style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE, style | (nint)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
        HwndSource.FromHwnd(_handle)!.AddHook(OnMessage);
        if (Config.Pinned is { } tab) _section = tab;
        Apply();
        Show();
        Order();
        FollowPin();
    }

    /// <summary>Takes the settings again: place, size, glass, widgets and sections.</summary>
    public void Apply()
    {
        var sections = Sections;
        if (_section != SearchId && sections.All(s => s.Id != _section)) _section = sections.FirstOrDefault()?.Id ?? "";
        BuildRest();
        BuildSelector();
        if (_open) Fill(animate: false); else Arrange(animate: false);
        _ = DressAsync();
        if (!IsVisible) return;
        FollowPin();
        if (Config.OnTop == _onTop) return;
        _onTop = Config.OnTop;
        Stack();
        // Its glass may be another now.
        Forget();
    }

    /// <summary>Opens the bar when it is pinned, and lets it close again when it no longer is.</summary>
    private void FollowPin()
    {
        var pinned = Config.Pinned is not null;
        if (pinned == _pinned) return;
        _pinned = pinned;
        if (pinned || IsMouseOver) Stack();
        // Pinned, a section may have a size of its own.
        if (_open) Fill(animate: false);
        if (!pinned) { Follow(IsMouseOver, force: true); return; }
        SetOpen(true);
        Stack();
    }

    private void TogglePin()
    {
        Sounds.Play(_pinned ? Cue.Off : Cue.On);
        _hub.ChangeSettings(_ => Config.Pinned = _pinned ? null : _section);
    }

    private void ToggleOnTop()
    {
        _hub.ChangeSettings(_ => Config.OnTop = !Config.OnTop);
        Sounds.Play(Config.OnTop ? Cue.On : Cue.Off);
        Say(Config.OnTop ? L.T("Este hub queda por encima de tus ventanas") : L.T("Este hub vuelve a quedar detrás de tus ventanas"));
    }

    private void Stack()
    {
        Order();
        ShowTools();
        LookBehind();
    }

    /// <summary>The selector and the line of text of a pinned bar come with the pointer and leave with it.</summary>
    private void ShowTools()
    {
        var bare = _open && _pinned && (_carried || !Attended);
        if (bare == _bare) return;
        _bare = bare;
        _selector.IsHitTestVisible = !bare;
        foreach (var e in new UIElement[] { _caption, _selector }) Ui.Fade(e, bare ? 0 : 1, bare ? 110 : 240, bare ? 0 : 120, Animated);
        Arrange(animate: true);
    }

    // ---- Size of the open bar ----

    /// <summary>How far the side from which it opens is from that side of the screen.</summary>
    private double Away
    {
        get
        {
            var (config, area) = (Config, Area);
            var free = config.Edge switch
            {
                DockEdge.Left => config.X * area.Width, DockEdge.Right => (1 - config.X) * area.Width,
                DockEdge.Top => config.Y * area.Height, _ => (1 - config.Y) * area.Height,
            };
            return config.X is null || config.Y is null ? config.Gap : Math.Max(config.Gap, free ?? 0);
        }
    }

    /// <summary>The largest tray that leaves room for the selector.</summary>
    private Size Most()
    {
        var area = Area;
        double s = S, gaps = 2 * Config.Gap, base_ = Config.Gap + Away;
        return Upright ? new Size(area.Width - base_ - 310 * s, area.Height - gaps - 80 * s) : new Size(area.Width - gaps - 100 * s, area.Height - base_ - 150 * s);
    }

    /// <summary>The size the user gave to the bar, or to a board or a list, which have their own. It does not matter whether it is pinned.</summary>
    private Size? Own(HubSection? section)
    {
        if (section is null) return null;
        var (width, height) = BarPage.Suits(section) ? (section.PinnedWidth, section.PinnedHeight) : Upright ? (Config.Deep, Config.Long) : (Config.Long, Config.Deep);
        return width is { } w && height is { } h ? Fit(section.Kind, new Size(w * S, h * S)) : null;
    }

    /// <param name="size">On the screen. Null goes back to the usual one.</param>
    private void Keep(HubSection section, Size? size)
    {
        if (BarPage.Suits(section)) (section.PinnedWidth, section.PinnedHeight) = (size?.Width / S, size?.Height / S);
        else if (size is { } given) Layout.Resize(Config, given.Width / S, given.Height / S);
        else Config.Long = Config.Deep = null;
    }

    /// <summary>A board or a list is shown, which is measured by its sides and not by what fits.</summary>
    public bool ShowsPage => BarPage.Suits(Current);

    /// <summary>How many things fit in the open bar with the tab it shows, across and down.</summary>
    public (int Columns, int Rows) Fits
    {
        get
        {
            var tiles = Gather();
            var (cell, columns, rows) = Seats(false, tiles);
            return (columns, rows);
        }
    }

    /// <summary>Leaves the room for exactly that many. The caller saves.</summary>
    public void Hold(int columns, int rows)
    {
        if (Current is not { } section || BarPage.Suits(section)) return;
        var cell = Cell(false, section, Gather(), T, Usual);
        Keep(section, new Size(columns * (cell.W + cell.GapX) - cell.GapX, rows * (cell.H + cell.GapY) - cell.GapY));
    }

    /// <summary>The sides of the board or list it shows, before the scale of the bar, and the most they can take.</summary>
    public (Size Now, Size Least, Size Most) Sides
    {
        get
        {
            var section = Current!;
            var now = Own(section) ?? PageRoom(section.Kind);
            Size least = Fit(section.Kind, default), most = Most();
            return (Plain(now), Plain(least), Plain(most));
            Size Plain(Size s) => new(Math.Round(s.Width / S), Math.Round(s.Height / S));
        }
    }

    /// <summary>Gives those sides to the board or list it shows. The caller saves.</summary>
    public void Hold(Size sides) => Keep(Current!, new Size(sides.Width * S, sides.Height * S));

    private Size Fit(SectionKind kind, Size size)
    {
        var most = Most();
        // Never less than a couple of things.
        var least = kind switch { SectionKind.Board => new Size(460, 240), SectionKind.Tasks => new Size(340, 240), _ => new Size(140 * Config.Things / 100, 62 * Config.Things / 100) };
        return new Size(Math.Max(least.Width * S, Math.Min(most.Width, size.Width)), Math.Max(least.Height * S, Math.Min(most.Height, size.Height)));
    }

    /// <summary>What surrounds the things in the tray.</summary>
    private Size Around => Upright ? new Size(48 * S, 48 * S) : new Size(56 * S, (_bare ? 44 : 22 + Below) * S);
    /// <summary>Room for the line of text under the things, and for the scroll bar under it when there is more to see.</summary>
    private double Below => TotalLines > Shown ? 60 : 50;

    /// <summary>The edges and corners of the tray, to drag them.</summary>
    private void MakeGrips()
    {
        for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
            {
                if (x == 0 && y == 0) continue;
                var (dx, dy) = (x, y);
                var grip = new Border { Background = Ui.Brush(Color.FromArgb(1, 0, 0, 0)), Visibility = Visibility.Hidden, Cursor = x == 0 ? Cursors.SizeNS : y == 0 ? Cursors.SizeWE : x == y ? Cursors.SizeNWSE : Cursors.SizeNESW };
                if (x != 0 && y != 0)
                    grip.Child = new Border
                    {
                        Width = 13, Height = 13, IsHitTestVisible = false, Margin = new Thickness(x < 0 ? 9 : 0, y < 0 ? 9 : 0, x > 0 ? 9 : 0, y > 0 ? 9 : 0),
                        BorderThickness = new Thickness(x < 0 ? 2 : 0, y < 0 ? 2 : 0, x > 0 ? 2 : 0, y > 0 ? 2 : 0),
                        CornerRadius = new CornerRadius(x < 0 && y < 0 ? 12 : 0, x > 0 && y < 0 ? 12 : 0, x > 0 && y > 0 ? 12 : 0, x < 0 && y > 0 ? 12 : 0),
                    }.Paint(Border.BorderBrushProperty, "GlassSoft");
                Point from = default;
                Size size = default;
                grip.MouseLeftButtonDown += (_, e) =>
                {
                    if (Current is not { } section) return;
                    e.Handled = true;
                    if (e.ClickCount == 2) { _hub.ChangeSettings(_ => Keep(section, null)); _desk.TellMoved(); return; }
                    from = Native.Cursor();
                    size = new Size(2 * _a.W - Around.Width, 2 * _a.H - Around.Height);
                    if (!grip.CaptureMouse()) return;
                    // The window grows once, to the largest size, and not with every movement.
                    _sizing = true;
                    Arrange(animate: false);
                };
                grip.MouseMove += (_, _) =>
                {
                    if (!_sizing || !grip.IsMouseCaptured || Current is not { } section) return;
                    var by = (Native.Cursor() - from) / VisualTreeHelper.GetDpi(this).DpiScaleX;
                    if (Own(section) is null && by.Length < 3) return;
                    // A centred tray grows to both sides, so that the edge stays under the pointer.
                    double alongX = !Upright && Config.Align == 1 ? 2 : 1, alongY = Upright && Config.Align == 1 ? 2 : 1;
                    var wanted = Fit(section.Kind, new Size(Math.Max(1, size.Width + by.X * dx * alongX), Math.Max(1, size.Height + by.Y * dy * alongY)));
                    Keep(section, wanted);
                    var before = (_cell, _columns, _lines, _sideways);
                    Measure();
                    if (_page is not null || before == (_cell, _columns, _lines, _sideways)) Arrange(animate: false);
                    else { Sounds.Play(Cue.Tick, 1.1); Fill(animate: false); }
                };
                grip.MouseLeftButtonUp += (_, e) => { e.Handled = true; grip.ReleaseMouseCapture(); };
                grip.LostMouseCapture += (_, _) =>
                {
                    if (!_sizing) return;
                    _sizing = false;
                    _hub.ChangeSettings(_ => { });
                    _desk.TellMoved();
                    Follow(IsMouseOver, force: true);
                };
                _grips.Add((grip, x, y));
                _root.Children.Add(grip);
            }
    }

    /// <summary>Only the sides that are free to move can be dragged: not the one against the edge of the screen.</summary>
    private void PlaceGrips(Rect a)
    {
        var (edge, align) = (Config.Edge, Config.Align);
        foreach (var (grip, x, y) in _grips)
        {
            bool Along(int side) => side == 0 || align == 1 || side == (align == 0 ? 1 : -1);
            var free = Upright ? (x == 0 || x == (edge == DockEdge.Left ? 1 : -1)) && Along(y) : (y == 0 || y == (edge == DockEdge.Top ? 1 : -1)) && Along(x);
            grip.Visibility = free && _open && !_searching ? Visibility.Visible : Visibility.Hidden;
            if (grip.Child is { } mark) mark.Opacity = _bare ? 0 : 0.9;
            const double corner = 26, inside = 8, outside = 4;
            double Start(int side, double from, double to, bool end) => side == 0 ? from + corner : end ? side < 0 ? from - outside : to - corner : side < 0 ? from - outside : to - inside;
            var isCorner = x != 0 && y != 0;
            double w = x == 0 ? Math.Max(0, a.Width - 2 * corner) : isCorner ? corner + outside : inside + outside, h = y == 0 ? Math.Max(0, a.Height - 2 * corner) : isCorner ? corner + outside : inside + outside;
            Place(grip, new Rect(Start(x, a.Left, a.Right, isCorner), Start(y, a.Top, a.Bottom, isCorner), w, h));
        }
    }

    private Int32Rect Pixels(Rect area)
    {
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        return new Int32Rect((int)((Left + area.X) * dpi), (int)((Top + area.Y) * dpi), (int)(area.Width * dpi), (int)(area.Height * dpi));
    }

    public nint Handle => _handle;

    public void Retake()
    {
        _retake = true;
        _ = DressAsync();
    }

    /// <summary>The wallpaper is changing: the glass shows only the live desktop until <see cref="Wear"/> brings a still of the new one.</summary>
    public void Doubt()
    {
        _dress++;
        (_doubt, _drifts, _former) = (true, false, true);
        Trust();
    }

    /// <summary>A still of the new wallpaper is ready.</summary>
    public void Wear()
    {
        (_doubt, _paleFor) = (false, null);
        Retake();
    }

    /// <summary>
    /// The still bends at the edge only while it matches the live wallpaper seen through the centre. Where the
    /// wallpaper moves, <see cref="FollowWallpaper"/> keeps it up to date.
    /// </summary>
    private void Trust()
    {
        _glass.Believe(OverWindows ? _scene is not null || !Plain : !_doubt && (_wall is not null || !_moved && !_carried));
    }

    /// <summary>Compares the still in the glass with what the wallpaper looks like now.</summary>
    public void Compare(WallShot now)
    {
        if (!UsesStill || _retake) return;
        if (now.Live != _shot!.Live) { if (now.Live) Retake(); return; }
        // About the smallest difference that shows as a ring.
        if (now.Distance(_shot, Covered()) < 6) return;
        _drifts = true;
        Trust();
    }

    /// <summary>The part of the screen under the main pane.</summary>
    private Rect Covered()
    {
        var screen = Home.Whole(Dpi);
        return new Rect((Left + _a.X - _a.W - screen.X) / screen.Width, (Top + _a.Y - _a.H - screen.Y) / screen.Height, 2 * _a.W / screen.Width, 2 * _a.H / screen.Height);
    }

    /// <summary>There are windows of other programs behind, so the glass is about them and not about the wallpaper. In the hand, it keeps the wallpaper.</summary>
    private bool OverWindows => _over && !_carried;
    public bool HasWindowsBehind => _over;
    /// <summary>Nothing but clear glass at rest: with no picture of what is behind, it can simply let it through.</summary>
    private bool Plain => Clear && !_open;
    // What was behind the last time it was looked at, and since when the ink suits it.
    private Scene? _scene;
    private (BitmapSource Image, Int32Rect Area)? _seen;
    private long _inkedAt, _shapedAt;
    private Rect _formerGlass;

    /// <summary>What has to be looked at to draw the glass over other windows. Null when there is no need.</summary>
    public (Int32Rect Area, Int32Rect Pane, nint[] Above, ulong Last, double Blur)? Watches()
    {
        if (!OverWindows || !IsVisible || Native.Hidden(_handle, Pixels(_a.Bounds))) return null;
        var area = Around_();
        // On its way to another shape, the glass still takes up the one before; and it always goes a little past its goal.
        var glass = _a.Bounds;
        if (_b.W > 1) glass.Union(_b.Bounds);
        if (Environment.TickCount64 - _shapedAt < 800) glass.Union(_formerGlass);
        // While an edge is dragged, the glass gets ahead of the next look.
        glass.Inflate(_sizing ? 90 : 24, _sizing ? 90 : 24);
        // Open, it blurs a little what is behind, whatever it is, so that its things can be told apart from it.
        return (area, Pixels(glass), Native.Above(_handle, area).ToArray(), _scene?.Mark ?? 0, Math.Max(_open ? 14 : 2, Look.Blur));
    }

    public void See(Scene scene, Int32Rect area)
    {
        if (_handle == 0 || !OverWindows || area != Around_()) return;
        var first = _scene is null;
        _scene = scene;
        if (scene.Image is not null) _seen = (scene.Image, area);
        if (scene.Image is not null && _hub.Settings.GlassOverWindows) _glass.Follow(scene.Image);
        ShowBehind();
        // A film behind must not keep turning the ink.
        if (!first && Environment.TickCount64 - _inkedAt < 1200) return;
        _inkedAt = Environment.TickCount64;
        SetTone();
    }

    /// <summary>What is behind is not what it was: the next look draws it again even if it has not moved.</summary>
    private void Forget()
    {
        if (_scene is not null) _scene = _scene with { Mark = 0 };
        ShowBehind();
        if (OverWindows) _desk.WatchWindows();
    }

    private void ShowBehind()
    {
        // Open and without looking at the windows, the wallpaper goes on behind its things.
        _glass.SeeThrough(!OverWindows || Plain || _hub.Settings.GlassOverWindows && _scene is null, softly: _hub.Settings.GlassOverWindows);
        Trust();
    }

    /// <summary>Whether windows of other programs lie behind the bar, which changes what its glass shows.</summary>
    public void LookBehind()
    {
        if (_handle == 0) return;
        var over = false;
        if (_open || Config.OnTop)
        {
            var area = _a.Bounds;
            if (_b.W > 1) area.Union(_b.Bounds);
            over = Native.CoversWindows(_handle, Pixels(area));
        }
        if (over == _over) return;
        (_over, _scene, _seen) = (over, null, null);
        ShowBehind();
        if (over) _desk.WatchWindows();
        else
        {
            // Back to the wallpaper.
            _dressed = null;
            _ = DressAsync();
        }
    }

    // ---- Geometry ----

    private static CellSize Cell(bool search, HubSection? section, List<Tile> tiles, double s, int room)
    {
        if (search) return new(100 * s, 124 * s, 8 * s, 8 * s, true);
        if (section?.Kind == SectionKind.Games) return new(66 * s, 99 * s, 14 * s, 14 * s, false);
        var items = tiles.Where(t => t.Item is not null).Select(t => t.Item!).ToList();
        var pages = items.Count(i => i.Look == ItemLook.Page) * 2 > items.Count;
        // Folders all look alike, and nobody recognises dozens of icons at a glance.
        var named = section?.ShowNames ?? (items.Any(i => i.IsFolder) || !pages && items.Count > room);
        if (pages) return named ? new(104 * s, 136 * s, 6 * s, 8 * s, true) : new(74 * s, 97 * s, 14 * s, 16 * s, false);
        return named ? new(100 * s, 98 * s, 6 * s, 8 * s, true) : new(62 * s, 62 * s, 18 * s, 18 * s, false);
    }

    /// <summary>The largest tray that the settings ask for and the screen allows.</summary>
    private Size Room()
    {
        var area = Area;
        double s = S, t = T, along = Math.Clamp(_hub.Settings.Columns, 4, 16) * Step * t - 14 * t, across = Math.Clamp(_hub.Settings.Rows, 1, 5) * 113 * t - 14 * t;
        return Upright
            ? new Size(Math.Min(Math.Min(area.Width * 0.5, Most().Width), Math.Clamp(_hub.Settings.Rows, 1, 5) * Step * t - 14 * t), Math.Min(area.Height - 2 * Config.Gap - 60 * s, along))
            : new Size(Math.Min(area.Width - 2 * Config.Gap - 80 * s, along), Math.Min(Math.Min(area.Height * 0.7, Most().Height), across));
    }

    /// <summary>A board or a list has its own size; it only shrinks where the screen is too small for it.</summary>
    private Size PageRoom(SectionKind kind)
    {
        var size = BarPage.SizeOf(kind);
        var most = Most();
        var scale = Math.Max(0.4, Math.Min(S, Math.Min(most.Width / size.Width, most.Height / size.Height)));
        return new Size(size.Width * scale, size.Height * scale);
    }

    private void Arrange(bool animate)
    {
        double s = S, round = Look.Round / 100;
        // With the room its shadow takes.
        var shown = _a.Bounds;
        if (_b.W > 1) shown.Union(_b.Bounds);
        shown.Inflate(Pad, Pad);
        shown.Intersect(new Rect(0, 0, double.IsNaN(Width) ? 0 : Width, double.IsNaN(Height) ? 0 : Height));
        var config = Config;
        var area = Area;
        var room = Room();
        var sizes = Sections.Where(BarPage.Suits).Select(x => PageRoom(x.Kind)).Concat(Sections.Select(Own).OfType<Size>());
        foreach (var page in _sizing ? sizes.Append(Most()) : sizes) room = new Size(Math.Max(room.Width, page.Width), Math.Max(room.Height, page.Height));
        var upright = Upright;

        // The window always has the size of the fullest tray, so opening it never resizes anything.
        var selector = SelectorSize();
        double sideX = 56 * s, topY = 22 * s, captionH = Below * s;
        double fullW, fullH;
        if (upright)
        {
            fullW = room.Width + 60 * s + 24 * s + Join + 210 * s;
            fullH = Math.Max(room.Height + 80 * s, selector.Height);
        }
        else
        {
            fullW = Math.Max(room.Width + sideX + 40 * s, selector.Width);
            fullH = room.Height + 70 * s + topY + 60 * s + Join + 56 * s;
        }
        double width = Math.Ceiling(fullW + 2 * Pad), height = Math.Ceiling(fullH + 2 * Pad);
        var away = Away;
        // Left by hand, the middle of the bar stays there as long as what it opens fits beside the margins.
        var free = config is { X: { } fx, Y: { } fy } ? upright ? area.Top + fy * area.Height : area.Left + fx * area.Width : (double?)null;
        var (left, top) = (config.Edge, config.Align) switch
        {
            (DockEdge.Left, _) => (area.Left + away - Pad, Along(area.Top, area.Bottom, height)),
            (DockEdge.Right, _) => (area.Right - away + Pad - width, Along(area.Top, area.Bottom, height)),
            (DockEdge.Top, _) => (Along(area.Left, area.Right, width), area.Top + away - Pad),
            _ => (Along(area.Left, area.Right, width), area.Bottom - away + Pad - height),
        };
        double Along(double from, double to, double size) => free is { } middle
            ? Math.Clamp(middle - size / 2, from + config.Gap - Pad, Math.Max(from + config.Gap - Pad, to - config.Gap + Pad - size))
            : config.Align switch
        {
            0 => from + config.Gap - Pad,
            2 => to - config.Gap + Pad - size,
            _ => from + (to - from - size) / 2,
        };
        (left, top) = _carried ? (Left, Top) : (Math.Round(left), Math.Round(top));
        // Where that middle falls inside the window.
        var axis = free - (upright ? top : left);
        var moved = Math.Abs(Left - left) > 0.5 || Math.Abs(Top - top) > 0.5 || Math.Abs(Width - width) > 0.5 || Math.Abs(Height - height) > 0.5 || double.IsNaN(Left);
        if (moved)
        {
            (_glass.Width, _glass.Height) = (width, height);
            (_retake, _moved) = (true, true);
            animate = false;
            Trust();
        }
        if (_sizing) animate = false;

        // Where each shape goes.
        var rest = RestSize();
        Rect a, b = default;
        if (_open)
        {
            double columnsW = _columns * _cell.W + (_columns - 1) * _cell.GapX, linesH = _lines * _cell.H + (_lines - 1) * _cell.GapY;
            double contentW = columnsW, contentH = linesH;
            // It follows the pointer while it is dragged, and then closes on what it holds, without a gap at the end.
            if (_sizing && Own(Current) is { } own) (contentW, contentH) = (own.Width, own.Height);
            a = _pinned || Own(Current) is not null
                // One thing found still needs room below for its name and the tab where it is.
                ? At(new Size(Math.Max(contentW + Around.Width, Finding && !upright ? 470 * s : 0), contentH + Around.Height))
                : upright
                ? At(new Size(columnsW + 48 * s, linesH + 48 * s))
                : At(new Size(Math.Max(columnsW + sideX, (_tiles.Count < 2 ? 470 : 330) * s), linesH + topY + captionH));
            b = config.Edge switch
            {
                DockEdge.Bottom => new Rect(Beside(a.Left, a.Right, selector.Width), a.Top - Join - selector.Height, selector.Width, selector.Height),
                DockEdge.Top => new Rect(Beside(a.Left, a.Right, selector.Width), a.Bottom + Join, selector.Width, selector.Height),
                DockEdge.Left => new Rect(a.Right + Join, Beside(a.Top, a.Bottom, selector.Height), selector.Width, selector.Height),
                _ => new Rect(a.Left - Join - selector.Width, Beside(a.Top, a.Bottom, selector.Height), selector.Width, selector.Height),
            };
            double Beside(double from, double to, double size) => axis is { } middle ? Math.Clamp(middle - size / 2, Pad, Math.Max(Pad, (upright ? height : width) - Pad - size)) : config.Align switch { 0 => from, 2 => to - size, _ => from + (to - from - size) / 2 };

            var x = a.Left + (a.Width - columnsW) / 2;
            // Pinned, the line of text comes and goes with the pointer, on the side that grows, so that the tiles stay still.
            var above = _pinned && config.Edge == DockEdge.Bottom;
            var y = upright ? a.Top + 24 * s : above ? a.Bottom - topY - contentH : a.Top + topY;
            // A little more than the tiles, so that an enlarged one is not cut.
            var spare = Spare;
            Place(_tray, new Rect(x - spare, y - spare, columnsW + 2 * spare, linesH + 2 * spare));
            Canvas.SetLeft(_sheet, spare);
            Canvas.SetTop(_sheet, spare);
            if (upright) Place(_caption, new Rect(b.Left + 22 * s, b.Bottom - 74 * s, Math.Max(0, b.Width - 40 * s), 56 * s));
            else Place(_caption, new Rect(a.Left + 24 * s, above ? a.Top + 14 * s : a.Bottom - (Below - 15) * s, Math.Max(0, a.Width - 48 * s), 26 * s));
            Place(_selector, b);
            PlaceThumb(a);
        }
        else a = At(rest);

        Rect At(Size size) => config.Edge switch
        {
            DockEdge.Bottom => new Rect(OnAxis(width, size.Width), height - Pad - size.Height, size.Width, size.Height),
            DockEdge.Top => new Rect(OnAxis(width, size.Width), Pad, size.Width, size.Height),
            DockEdge.Left => new Rect(Pad, OnAxis(height, size.Height), size.Width, size.Height),
            _ => new Rect(width - Pad - size.Width, OnAxis(height, size.Height), size.Width, size.Height),
        };
        double OnAxis(double whole, double size) => axis is { } middle ? Math.Clamp(middle - size / 2, Pad, Math.Max(Pad, whole - Pad - size)) : config.Align switch { 0 => Pad, 2 => whole - Pad - size, _ => (whole - size) / 2 };

        _a = Blob.From(a, _open ? 34 * s * round : Math.Min(a.Width, a.Height) / 2 * round);
        _b = _open && !_bare ? Blob.From(b, 26 * s * round) : new Blob(_a.X, _a.Y, 0, 0, 0);
        _glass.Animations = Animated;
        _glass.Move(_a, _b, animate);
        Place(_rest, At(rest));
        PlaceGrips(a);
        var hit = _open && !_bare ? Rect.Union(a, b) : a;
        hit.Inflate(_open ? 14 : 6, _open ? 14 : 6);
        Place(_hit, hit);
        var veil = a;
        veil.Inflate(5, 5);
        Place(_veil, veil);
        _veil.CornerRadius = new CornerRadius(_a.R + 5);
        if (moved)
        {
            MoveTo(left, top, width, height, shown);
            if (_wall is not null) _glass.Follow(_wall.Behind(Around_()));
            else if (OverWindows && _seen is { } seen && _hub.Settings.GlassOverWindows)
            {
                // The picture is of the window as it was: stretched over the new one, it would show something else until the next look.
                _seen = (Backdrop.Recrop(seen.Image, seen.Area, Around_()), Around_());
                _glass.Follow(_seen.Value.Image);
                _desk.WatchWindows();
            }
        }
        SetTone();
        if (moved) _ = DressAsync();
    }

    /// <summary>
    /// Place and size change in one step, once everything in the window is where it goes. When the user takes an edge
    /// or lets it go, the change is covered: see <see cref="Cover"/>.
    /// </summary>
    /// <param name="before">What it showed until now, in its former place.</param>
    private void MoveTo(double left, double top, double width, double height, Rect before)
    {
        if (IsVisible && HwndSource.FromHwnd(_handle)?.CompositionTarget is { } target)
        {
            _root.UpdateLayout();
            Vector scale = new(target.TransformToDevice.M11, target.TransformToDevice.M22);
            void Move() => Native.SetWindowPos(_handle, 0, (int)Math.Round(left * scale.X), (int)Math.Round(top * scale.Y), (int)Math.Round(width * scale.X), (int)Math.Round(height * scale.Y), Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            if (_sizing == _sized && !_landing) Move();
            else Cover.During(_handle, Pixels(before), Move);
            _sized = _sizing;
        }
        (Width, Height, Left, Top) = (width, height, left, top);
    }

    private static void Place(FrameworkElement e, Rect r)
    {
        Canvas.SetLeft(e, r.X);
        Canvas.SetTop(e, r.Y);
        (e.Width, e.Height) = (r.Width, r.Height);
    }

    private void PlaceThumb(Rect tray)
    {
        var total = TotalLines;
        var more = _open && total > Shown;
        _thumb.Visibility = more ? Visibility.Visible : Visibility.Hidden;
        Soften(more);
        if (!more) return;
        // Sideways, along the end of the glass: the covers swell under the pointer and the title goes between both.
        double x = Canvas.GetLeft(_tray) + Spare, y = Canvas.GetTop(_tray) + Spare, w = _tray.Width - 2 * Spare, h = _tray.Height - 2 * Spare;
        double length = 52 * S, thick = Math.Max(3, 3.5 * S), size = Math.Max(3 * thick, length * Shown / total);
        var line = Flows ? _flow.At / LineStep : _first;
        var at = (length - size) * Math.Clamp(line / Math.Max(1, total - Shown), 0, 1);
        Place(_thumb, _sideways ? new Rect(x + (w - length) / 2, tray.Bottom - 12 * S, length, thick) : new Rect(tray.Right - 13 * S, y + (h - length) / 2, thick, length));
        Place(_track, new Rect(0, 0, _thumb.Width, _thumb.Height));
        Place(_spot, _sideways ? new Rect(at, 0, size, thick) : new Rect(0, at, thick, size));
        _track.CornerRadius = _spot.CornerRadius = new CornerRadius(thick / 2);
    }

    /// <summary>Shows for a moment how far one has gone.</summary>
    private void Glimpse()
    {
        if (_thumb.Visibility != Visibility.Visible) return;
        if (!_glimpse.IsEnabled) Ui.Fade(_thumb, 0.9, 140, 0, Animated);
        _glimpse.Stop();
        _glimpse.Start();
    }

    /// <summary>What goes on beyond an end of the tray fades out there instead of being cut.</summary>
    private void Soften(bool more)
    {
        if (!more || Spare < 4) { _tray.OpacityMask = null; return; }
        var share = Math.Min(0.2, Spare * 1.2 / Math.Max(1, _sideways ? _tray.Width : _tray.Height));
        if (_tray.OpacityMask is LinearGradientBrush { GradientStops: [_, var now, ..] } old && old.EndPoint.X > 0 == _sideways && Math.Abs(now.Offset - share) < 0.001) return;
        _tray.OpacityMask = Ui.Frozen(new LinearGradientBrush([new(Colors.Transparent, 0), new(Colors.Black, share), new(Colors.Black, 1 - share), new(Colors.Transparent, 1)], new Point(0, 0), _sideways ? new Point(1, 0) : new Point(0, 1)));
    }

    // A line is what scrolling moves by: a row of tiles, or a column of them when it goes sideways.
    private int PerLine => Math.Max(1, _sideways ? _lines : _columns);
    private int Shown => _sideways ? _columns : _lines;
    private int TotalLines => (_tiles.Count + PerLine - 1) / PerLine;
    private double LineStep => _sideways ? _cell.W + _cell.GapX : _cell.H + _cell.GapY;
    /// <summary>The covers of the games move with weight.</summary>
    private bool Flows => _hub.Settings.Flow && Animated && _page is null && Current?.Kind == SectionKind.Games && !(_searching && _box.Text.Trim().Length > 0);
    private double Spare => Flows ? 21 * T : Math.Min(8, _sideways ? Math.Min(_cell.GapX, _cell.GapY) : _cell.GapY);

    private void SetTone()
    {
        if (_shot is null) return;
        var look = Look;
        var behind = OverWindows && _scene is not null ? _scene.Bright : _shot.Behind(Covered());
        var tint = Images.Luminance(Desk.TintColor(look, _shot, _pale));
        // Judged by what the glass ends up looking like, not by the wallpaper alone.
        var light = behind * (1 - look.Tint / 100) + Math.Sqrt(tint) * look.Tint / 100;
        light = light + (1 - light) * look.Bright / 100 * 0.4;
        _lit = light;
        DressPage();
        // It takes a clear difference to change, or a moving wallpaper would keep turning the ink.
        if (Legible.DarkInk(light, _light) == _light) return;
        _light = !_light;
        Ui.Tone(Resources, _light);
        BuildRest();
    }

    // Whether the glass is the pale kind or the dark one, and the wallpaper and the place it was chosen for.
    private bool _pale;
    private (Rect Area, bool Live)? _paleFor;

    /// <summary>
    /// Chosen from the wallpaper where the bar rests. The windows that pass behind and the size it takes when it opens
    /// have no say, or it would keep turning from pale to dark.
    /// </summary>
    private void ChooseGlass()
    {
        if (_shot is null || _carried || _open && !_pinned && _paleFor is not null) return;
        var area = Covered();
        var same = _paleFor is { } then && then.Live == _shot.Live
            && Math.Abs(then.Area.X + then.Area.Width / 2 - area.X - area.Width / 2) < 0.05 && Math.Abs(then.Area.Y + then.Area.Height / 2 - area.Y - area.Height / 2) < 0.05;
        _pale = Legible.PaleGlass(_shot.Behind(area), same ? _pale : null);
        if (!same) _paleFor = (area, _shot.Live);
    }

    private void DressPage()
    {
        if (_shot is not null) _page?.Wear(Desk.TintColor(Look, _shot, light: false), _lit);
    }

    private async Task DressAsync()
    {
        var stamp = ++_dress;
        // Several changes in a row, such as a slider being dragged, are drawn once.
        await Dispatcher.Yield(DispatcherPriority.Input);
        if (stamp != _dress || _handle == 0) return;
        if (_retake || _shot is null)
        {
            var shot = await Desk.ShootAsync(new Rect(Left, Top, Width, Height), Dpi);
            if (stamp != _dress) return;
            // The engine did not give its picture this time: the one it gave before is closer to the truth.
            if (!shot.Live && _shot?.Live == true && !_former && !_moved && Wallpaper.Source(Home.Bounds) != 0) shot = _shot;
            (_shot, _retake, _former, _takenAt) = (shot, false, false, DateTime.UtcNow);
            if (!_drifts) _desk.TidySoon();
        }
        var look = Look;
        // Always a little soft: bent and split into colours, a sharp star would leave green and red specks.
        var image = OverWindows && _scene is not null && _hub.Settings.GlassOverWindows || _dressed == _shot && _dressedBlur == look.Blur ? null : await Task.Run(() => _shot.Blurred(Math.Max(2, look.Blur)));
        if (stamp != _dress) return;
        if (image is not null) (_dressed, _dressedBlur) = (_shot, look.Blur);
        ChooseGlass();
        SetTone();
        _glass.Dress(image, Desk.LightAt(_shot, Left, Top, Dpi), _shot.LightColor, Desk.TintColor(look, _shot, _pale), look);
        _moved = false;
        if (!_carried) _wall = null;
        Trust();
    }

    // ---- At rest ----

    private void BuildRest()
    {
        var config = Config;
        var (ink, soft) = ((Brush)Resources["GlassInk"], (Brush)Resources["GlassSoft"]);
        var narrow = Upright || config.Shape == DockShape.Drop;
        var panel = new StackPanel { Orientation = Upright ? Orientation.Vertical : Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        if (config.Shape != DockShape.Line)
        {
            if (_id != "main" && config.Sign != SignLook.None && Sections.FirstOrDefault() is { } section) panel.Children.Add(Sign(section, config, ink));
            foreach (var kind in config.Widgets)
            {
                // A drop has room for one thing.
                if (config.Shape == DockShape.Drop && panel.Children.Count > 0) break;
                if (Widgets.Make(kind, _hub, _desk.Pulse, ink, soft, S, narrow, config.Clock) is not { } widget) continue;
                if (panel.Children.Count > 0)
                    panel.Children.Add(new Border
                    {
                        Background = soft, Opacity = 0.28, Width = Upright ? 18 * S : 1, Height = Upright ? 1 : 18 * S,
                        Margin = Upright ? new Thickness(0, 12 * S, 0, 12 * S) : new Thickness(16 * S, 0, 16 * S, 0), VerticalAlignment = VerticalAlignment.Center,
                    });
                panel.Children.Add(widget);
            }
        }
        _rest.Child = panel;
        panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
    }

    /// <summary>What a bar of its own holds, said with a drawing, a name or both.</summary>
    private FrameworkElement Sign(HubSection section, DockConfig config, Brush ink)
    {
        var drop = config.Shape == DockShape.Drop;
        var both = config.Sign == SignLook.Both;
        var name = Widgets.Label(section.Name, (drop || both && Upright ? 12.5 : 16) * S, ink);
        if (drop || both && Upright) (name.MaxWidth, name.TextTrimming) = ((drop ? 72 : 60) * S, TextTrimming.CharacterEllipsis);
        else if (Upright) name.LayoutTransform = new RotateTransform(config.Edge == DockEdge.Left ? -90 : 90);
        if (config.Sign == SignLook.Name) return name;
        var drawing = Widgets.Glyph(Signs.For(section), ink, (drop && !both ? 40 : 30) * S, 1.5 * Math.Max(1, S));
        if (!both) return drawing;
        var stacked = drop || Upright;
        drawing.Margin = stacked ? new Thickness(0, 0, 0, 4 * S) : new Thickness(0, 0, 11 * S, 0);
        return new StackPanel { Orientation = stacked ? Orientation.Vertical : Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { drawing, name } };
    }

    private Size RestSize()
    {
        var s = S;
        var content = (_rest.Child as FrameworkElement)?.DesiredSize ?? default;
        var empty = content.Width < 1;
        var least = _id == "main" ? 1 : 0.62;
        return Config.Shape switch
        {
            DockShape.Drop => new Size(92 * s, 92 * s),
            DockShape.Line => Upright ? new Size(9 * s, 240 * s) : new Size(240 * s, 9 * s),
            _ => Upright
                ? new Size(Math.Max(72 * s, content.Width + 24 * s), empty ? 148 * s : Math.Max(120 * least * s, content.Height + (_id == "main" ? 48 : 40) * s))
                : new Size(empty ? 232 * s : Math.Max(150 * least * s, content.Width + 64 * s), Math.Max(62 * s, content.Height + 18 * s)),
        };
    }

    private void OnPulse()
    {
        BuildRest();
        if (!_open) Arrange(animate: true);
        (_page as TasksPage)?.Refresh();
        // An animated wallpaper drifts away from the still in the glass.
        if (DateTime.UtcNow - _takenAt > TimeSpan.FromMinutes(3)) Retake();
    }

    // ---- Selector ----

    private Size SelectorSize()
    {
        var s = S;
        if (_selector.Children.Count == 0) return default;
        _selector.Width = _selector.Height = double.NaN;
        foreach (FrameworkElement child in _selector.Children) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = _selector.Children.Cast<FrameworkElement>().Max(c => c.DesiredSize.Width), h = _selector.Children.Cast<FrameworkElement>().Max(c => c.DesiredSize.Height);
        return Upright ? new Size(Math.Clamp(w, 200 * s, 240 * s), h + 92 * s) : new Size(Math.Clamp(w, 250 * s, Area.Width - 200), 54 * s);
    }

    private void BuildSelector()
    {
        double s = S, tall = 38 * s;
        var tabs = new StackPanel { Orientation = Upright ? Orientation.Vertical : Orientation.Horizontal };
        foreach (var section in Sections)
        {
            var look = _hub.Settings.TabLook;
            object label = section.Name;
            if (look is SignLook.Icon or SignLook.Both)
            {
                var drawing = Ui.Icon(Signs.For(section), 21 * s, 1.5);
                label = drawing;
                if (look == SignLook.Both || Upright)
                {
                    drawing.Margin = new Thickness(0, 0, 8 * s, 0);
                    label = new StackPanel { Orientation = Orientation.Horizontal, Children = { drawing, new TextBlock { Text = section.Name, VerticalAlignment = VerticalAlignment.Center } } };
                }
            }
            var tab = Ui.Press(label, section.Name, () => ShowSection(section.Id));
            if (look == SignLook.Icon) tab.ToolTip = section.Name;
            (tab.Height, tab.FontSize, tab.Tag, tab.AllowDrop) = (tall, 15 * s, section.Id, true);
            tab.Padding = new Thickness(15 * s, 0, 15 * s, 0);
            tab.Margin = Upright ? new Thickness(0, 0, 0, 3 * s) : new Thickness(0, 0, 3 * s, 0);
            tab.HorizontalContentAlignment = Upright ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            Ui.SetRound(tab, new CornerRadius(tall / 2));
            tab.MouseRightButtonUp += (_, e) => { e.Handled = true; Pop(Menus.Section(_desk, section), tab); };
            // A tile being sorted stays in its section.
            Pull(tab, section);
            tab.DragEnter += (_, _) => { if (!_dragging) ShowSection(section.Id); };
            tabs.Children.Add(tab);
        }
        PaintTabs(tabs);

        // Beside a side bar they would not fit in one row.
        var tools = new WrapPanel { MaxWidth = Upright ? 4 * tall + 1 : double.PositiveInfinity, HorizontalAlignment = HorizontalAlignment.Left, Margin = Upright ? new Thickness(0, 6 * s, 0, 0) : new Thickness(6 * s, 0, 0, 0) };
        tools.Children.Add(Ui.IconPress(Ui.SearchIcon, L.T("Buscar"), BeginSearch, tall, 23 * s));
        tools.Children.Add(Ui.IconPress(Ui.PlusIcon, L.T("Añadir"), () => Pop(Menus.Plus(_desk, Current, NewSection), _selector), tall, 23 * s));
        // What belongs to the tab in view, apart from what belongs to the whole hub.
        if (Current is { } shown) tools.Children.Add(Ui.IconPress(Ui.MoreIcon, L.F($"Opciones de {shown.Name}"), () => Pop(Menus.Section(_desk, shown), _selector), tall, 23 * s));
        // Any empty part of the glass moves the bar too, but nobody would know without seeing where to take it.
        var handle = new Border { Width = tall, Height = tall, CornerRadius = new CornerRadius(tall / 2), Cursor = Cursors.SizeAll, Child = Ui.Icon(Ui.MoveIcon, 21 * s), ToolTip = L.T("Arrastra para mover la barra") };
        handle.Paint(System.Windows.Documents.TextElement.ForegroundProperty, "GlassSoft").Background = Brushes.Transparent;
        AutomationProperties.SetName(handle, L.T("Mover la barra"));
        handle.MouseEnter += (_, _) => handle.Paint(Border.BackgroundProperty, "GlassFill");
        handle.MouseLeave += (_, _) => handle.Background = Brushes.Transparent;
        Grab(handle, _desk.Arrange);
        var pinned = Config.Pinned is not null;
        var pin = Ui.IconPress(Ui.PinIcon, pinned ? L.T("Dejar de mantener abierta") : L.T("Mantener abierta"), TogglePin, tall, 23 * s);
        if (pinned) pin.Paint(BackgroundProperty, "GlassFill2").Paint(ForegroundProperty, "GlassInk");
        tools.Children.Add(pin);
        var front = Ui.IconPress(Ui.FrontIcon, Config.OnTop ? L.T("Dejar de estar siempre visible") : L.T("Siempre visible"), ToggleOnTop, tall, 23 * s);
        if (Config.OnTop) front.Paint(BackgroundProperty, "GlassFill2").Paint(ForegroundProperty, "GlassInk");
        tools.Children.Add(front);
        tools.Children.Add(handle);
        tools.Children.Add(Ui.IconPress(Ui.TuneIcon, L.T("Personalizar el hub"), () => _desk.Personalize(_id), tall, 23 * s));
        tools.Children.Add(Ui.IconPress(Ui.GearIcon, L.T("Configuración"), _desk.Configure, tall, 23 * s));
        var browse = new StackPanel { Orientation = tabs.Orientation, Margin = new Thickness(8 * s), HorizontalAlignment = Upright ? HorizontalAlignment.Stretch : HorizontalAlignment.Center, VerticalAlignment = Upright ? VerticalAlignment.Top : VerticalAlignment.Center, Children = { tabs, tools } };
        browse.Visibility = _searching ? Visibility.Hidden : Visibility.Visible;

        (_box.Parent as Panel)?.Children.Remove(_box);
        (_box.FontSize, _box.Height, _box.MinWidth) = (17 * s, tall, 120 * s);
        var hint = Ui.Words(L.T("Buscar"), 17 * s, "GlassSoft");
        (hint.VerticalAlignment, hint.IsHitTestVisible, hint.Margin) = (VerticalAlignment.Center, false, new Thickness(3, 0, 0, 0));
        hint.Visibility = _box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        _hint = hint;
        var glyph = Ui.Icon(Ui.SearchIcon, 23 * s);
        glyph.Paint(System.Windows.Documents.TextElement.ForegroundProperty, "GlassSoft");
        glyph.Margin = new Thickness(12 * s, 0, 10 * s, 0);
        var close = Ui.IconPress(Ui.CloseIcon, L.T("Cerrar la búsqueda"), () => EndSearch(close: false), tall, 20 * s);
        DockPanel.SetDock(glyph, Dock.Left);
        DockPanel.SetDock(close, Dock.Right);
        var search = new DockPanel { Margin = new Thickness(8 * s), VerticalAlignment = Upright ? VerticalAlignment.Top : VerticalAlignment.Center, Children = { glyph, close, new Grid { Children = { hint, _box } } } };
        search.Visibility = _searching ? Visibility.Visible : Visibility.Hidden;

        _selector.Children.Clear();
        _selector.Children.Add(browse);
        _selector.Children.Add(search);
    }

    private void PaintTabs(StackPanel tabs)
    {
        foreach (var tab in tabs.Children.OfType<Button>())
        {
            var current = (string)tab.Tag == _section;
            if (current) tab.Paint(BackgroundProperty, "GlassFill2").Paint(ForegroundProperty, "GlassInk");
            else { tab.Background = Brushes.Transparent; tab.ClearValue(ForegroundProperty); }
            AutomationProperties.SetItemStatus(tab, current ? L.T("Seleccionada") : "");
        }
    }

    private void ShowSection(string id)
    {
        if (_section == id && _open) return;
        if (_open) Sounds.Play(Cue.Tab);
        StopWriting();
        // What was said belongs to the tab that is left.
        _message.Stop();
        _section = id;
        BuildSelector();
        if (_open) Fill(animate: true);
    }

    private void NewSection(SectionKind kind, string suggested) => Ask.Text(_desk, L.T("Nueva pestaña"), L.T("¿Cómo se llama?"), kind == SectionKind.Items ? "" : suggested, L.T("Crear"), name =>
    {
        HubSection? added = null;
        _hub.EditLayout(s => added = Layout.AddSection(s, name, _id, kind));
        _section = added!.Id;
        Apply();
        SetOpen(true);
        if (kind == SectionKind.Items) Say(L.T("Arrastra aquí archivos, programas o carpetas, o usa el botón +."));
    });

    // ---- Tray ----

    private void Reload()
    {
        // The tiles cannot be replaced while one of them is being dragged.
        if (_dragging) _stale = true;
        else if (_open) Fill(animate: false);
    }

    private List<Tile> Gather()
    {
        if (_searching && _box.Text.Trim() is { Length: > 0 } text)
        {
            var visible = _hub.Settings.Sections.Where(s => s.Visible).ToList();
            var ids = visible.Select(s => s.Id).ToHashSet();
            var wanted = Library.Fold(text);
            var games = visible.Any(s => s.Kind == SectionKind.Games) ? Library.Query(_hub.Games, new LibraryFilter(text), SortMode.Recent) : [];
            var own = games.Select(Of).Concat(ItemLibrary.Search(_hub.Items.Where(i => ids.Contains(i.SectionId)), text).Select(Of))
                .OrderBy(t => t.Item?.Missing == true)
                .ThenBy(t => Library.Fold(t.Title).StartsWith(wanted, StringComparison.Ordinal) ? 0 : t.Title.Split(' ', '-', '(').Any(w => Library.Fold(w).StartsWith(wanted, StringComparison.Ordinal)) ? 1 : 2).ToList();
            // Then what is installed and was never added, and what is written.
            var known = own.Select(t => Library.Fold(t.Title)).ToHashSet();
            own.AddRange(ItemLibrary.Search(_hub.Programs, text).Where(p => known.Add(Library.Fold(p.Title))).Take(12).Select(p => new Tile(p.Title, L.T("Instalado en este PC"), Item: p)));
            own.AddRange(_hub.Notes.Find(visible.Where(BarPage.Suits).Select(s => s.Id), text).Take(12).Select(n =>
            {
                var section = visible.First(s => s.Id == n.Section);
                var words = string.Join(' ', n.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                return new Tile(words.Length > 80 ? words[..80] + "…" : words, L.F($"En {section.Name}"), Glyph: Signs.For(section), Act: () => _desk.Visit(section));
            }));
            return own;
        }
        if (Current is not { } section || BarPage.Suits(section)) return [];
        if (section.Kind == SectionKind.Games)
            return [.. Library.InSection(_hub.Games, section, _hub.Settings.Sort).Select(Of), new Tile(L.T("Biblioteca"), L.T("Todos los juegos a pantalla grande"), Glyph: Ui.GridIcon)];
        return [.. ItemLibrary.InSection(_hub.Items, section).Select(Of), new Tile(L.T("Añadir"), L.T("También puedes arrastrarlo aquí"), Glyph: Ui.PlusIcon)];
    }

    private static Tile Of(HubGame g) => new(g.Title, "", Game: g);
    private static Tile Of(HubItem i) => new(i.Title, i.Missing ? L.T("No se encuentra") : i.IsFolder ? L.T("Carpeta") : i.Look == ItemLook.Page ? Text.Day(i.Modified) : "", Item: i);

    /// <summary>Puts the things of the section, or of the search, in the tray.</summary>
    private void Fill(bool animate)
    {
        _from = _to = -1;
        var keep = _tiles.Count > 0 && !animate ? _first : 0;
        _tiles = Gather();
        Measure();
        var search = _searching && _box.Text.Trim().Length > 0;
        _first = Math.Clamp(keep, 0, Math.Max(0, TotalLines - Shown));
        foreach (var tile in _made.Values) _sheet.Children.Remove(tile);
        _made.Clear();
        _flow.Clear();
        _scroll.BeginAnimation(TranslateTransform.XProperty, null);
        _scroll.BeginAnimation(TranslateTransform.YProperty, null);
        (_scroll.X, _scroll.Y) = _sideways ? (-_first * LineStep, 0.0) : (0.0, -_first * LineStep);
        _selected = search && _tiles.Count > 0 ? 0 : -1;
        _flow.Lay(_sideways, new Size(_cell.W, _cell.H), LineStep, (TotalLines - Shown) * LineStep);
        if (Flows) _flow.Place(_first * LineStep);
        Make(animate, 0);
        if (animate && Flows) _flow.Enter(0);
        Describe();
        Arrange(animate: true);
    }

    /// <summary>How large the tiles are and how many fit.</summary>
    private void Measure()
    {
        ShowPage();
        var search = Finding;
        var room = Own(Current) ?? Room();
        _sideways = false;
        (_cell, var most, var lines) = Seats(search, _tiles);
        // Few things make one short line; more fill the width.
        _columns = Upright && Own(Current) is null ? most : Math.Clamp(_tiles.Count, 1, most);
        _lines = Math.Clamp(TotalLines, 1, lines);
        _sideways = !search && _page is null && room.Width > room.Height && _tiles.Count > _columns * _lines;
        if (_page is not null) (_cell, _columns, _lines) = (new CellSize(_page.Width * _pageScale, _page.Height * _pageScale, 0, 0, false), 1, 1);
    }

    private (CellSize Cell, int Columns, int Rows) Seats(bool search, List<Tile> tiles)
    {
        var own = Own(Current);
        var room = own ?? Room();
        var cell = Cell(search, Current, tiles, search ? S : T, Usual);
        double down = (room.Height + cell.GapY) / (cell.H + cell.GapY);
        return (cell, Math.Max(1, (int)((room.Width + cell.GapX + 1) / (cell.W + cell.GapX))), Math.Max(1, Upright || own is not null ? (int)(down + 0.01) : (int)Math.Round(down)));
    }

    private double _pageScale = 1;

    /// <summary>
    /// Puts the page of the current tab in the tray, or takes it away. While the tab stays the same so does its page:
    /// the tray is filled again whenever a file or a game changes, and that must not interrupt who is writing.
    /// </summary>
    private void ShowPage()
    {
        var section = _searching && _box.Text.Trim().Length > 0 ? null : Current;
        if (!BarPage.Suits(section)) { DropPage(); return; }
        if (_page?.SectionId != section!.Id)
        {
            DropPage();
            _page = BarPage.For(this, _hub, section);
            Canvas.SetLeft(_page, 0);
            Canvas.SetTop(_page, 0);
            _sheet.Children.Add(_page);
            DressPage();
        }
        var usual = BarPage.SizeOf(section.Kind);
        var own = Own(section);
        _pageScale = own is null ? PageRoom(section.Kind).Width / usual.Width : S;
        (_page!.Width, _page.Height) = own is { } given ? (given.Width / S, given.Height / S) : (usual.Width, usual.Height);
        _page.LayoutTransform = new ScaleTransform(_pageScale, _pageScale);
    }

    private void DropPage()
    {
        if (_page is null) return;
        StopWriting();
        _sheet.Children.Remove(_page);
        _page = null;
        _hub.SaveNotes();
    }

    /// <summary>Builds the tiles of the lines in view. Those out of view do not exist until they are reached.</summary>
    private void Make(bool animate, int delay)
    {
        // One line more than what is seen, so that its pictures are ready when it arrives.
        // And the last one of the line above, which comes into view when another tile takes its place.
        for (var i = Math.Max(0, _first * PerLine - 1); i < Math.Min(_tiles.Count, (_first + Shown + 1) * PerLine); i++)
        {
            if (_made.ContainsKey(i)) continue;
            var tile = MakeTile(i);
            var at = Seat(i);
            Canvas.SetLeft(tile, at.X);
            Canvas.SetTop(tile, at.Y);
            _made[i] = tile;
            _sheet.Children.Add(tile);
            if (Flows) _flow.Add(tile);
            if (!animate || !Animated) continue;
            var wait = delay + Math.Min(i - _first * PerLine, 18) * 20;
            tile.Opacity = 0;
            Ui.Fade(tile, 1, 260, wait, true);
            if (Flows) continue;
            var rise = new TranslateTransform(0, 14 * S);
            tile.RenderTransform = rise;
            rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(420)) { BeginTime = TimeSpan.FromMilliseconds(wait), EasingFunction = Ui.Ease });
        }
    }

    private Button MakeTile(int index)
    {
        var tile = _tiles[index];
        double s = Finding ? S : T;
        var picture = new Grid { RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
        FrameworkElement content = picture;
        if (_cell.Named)
        {
            var name = Ui.Words(tile.Title, 12.5 * s, "GlassInk");
            (name.TextAlignment, name.TextTrimming, name.Height, name.LineHeight, name.LineStackingStrategy) = (TextAlignment.Center, TextTrimming.CharacterEllipsis, 32 * s, 15.5 * s, LineStackingStrategy.BlockLineHeight);
            name.Margin = new Thickness(0, 7 * s, 0, 0);
            DockPanel.SetDock(name, Dock.Bottom);
            content = new DockPanel { Children = { name, picture } };
        }
        var button = Ui.Press(content, tile.Title, () => Launch(tile), "TileButton");
        (button.Width, button.Height) = (_cell.W, _cell.H);
        var boxH = _cell.Named ? _cell.H - 39 * s : _cell.H;

        if (tile.Glyph is { } glyph)
        {
            var plate = new Border { CornerRadius = new CornerRadius(12 * s), Child = Ui.Icon(glyph, 26 * s) }.Paint(Border.BackgroundProperty, "GlassFill");
            plate.Paint(System.Windows.Documents.TextElement.ForegroundProperty, "GlassInk");
            (plate.Width, plate.Height) = _cell.Named ? (boxH, boxH) : (_cell.W, _cell.H);
            picture.Children.Add(plate);
        }
        else if (tile.Game is { } game) _ = DrawGameAsync(picture, game, _cell.Named ? new Size(boxH * 2 / 3, boxH) : new Size(_cell.W, _cell.H), s);
        else if (tile.Item is { } item)
        {
            _ = DrawItemAsync(picture, item, new Size(_cell.W, boxH), s);
            if (item.Look == ItemLook.Page && !_searching)
            {
                var copy = Ui.IconPress(Ui.CopyIcon, L.F($"Copiar {item.Title}"), () => Copy(item), 32 * s, 18 * s);
                (copy.Background, copy.Foreground, copy.ToolTip) = (Ui.Brush(Color.FromRgb(0x15, 0x17, 0x1C)), Brushes.White, L.T("Copiar el archivo"));
                (copy.HorizontalAlignment, copy.VerticalAlignment, copy.Visibility) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, Visibility.Hidden);
                copy.Margin = new Thickness(0, 0, -5 * s, -5 * s);
                button.MouseEnter += (_, _) => copy.Visibility = Visibility.Visible;
                button.MouseLeave += (_, _) => copy.Visibility = Visibility.Hidden;
                picture.Children.Add(copy);
                Panel.SetZIndex(copy, 1);
            }
        }

        button.MouseEnter += (_, _) => Select(index);
        button.GotKeyboardFocus += (_, _) => Select(index);
        button.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            Pop(tile.Act is not null ? null : tile.Game is { } g ? Menus.Game(_desk, g, _searching ? null : Current) : tile.Item is { } i ? Menus.Item(_desk, i) : Current is { } section ? Menus.Section(_desk, section) : null, button);
        };
        Point? pressed = null;
        button.PreviewMouseLeftButtonDown += (_, e) => pressed = e.GetPosition(this);
        button.PreviewMouseMove += (_, e) =>
        {
            if (tile.Glyph is not null || pressed is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
            var by = e.GetPosition(this) - from;
            if (Math.Abs(by.X) + Math.Abs(by.Y) < 12) return;
            pressed = null;
            Drag(button, tile, index);
        };
        return button;
    }

    // ---- Sorting ----

    /// <summary>Over its own tray a tile changes place; over another program, a file is handed to it.</summary>
    private void Drag(Button button, Tile tile, int index)
    {
        var data = new DataObject("Desklean.Tile", tile.Title);
        // Games and broken shortcuts can be sorted, but there is no file to give away.
        if (tile.Item is { Missing: false } item) data.SetData(DataFormats.FileDrop, new[] { item.Path });
        var section = _searching ? null : Current;
        if (section is not null)
        {
            _from = _to = index;
            Ui.Fade(button, 0.45, 120, 0, Animated);
        }
        GiveFeedbackEventHandler feedback = (_, e) =>
        {
            if (!Sorting(PointFromScreen(Native.Cursor()))) { Shift(_from); return; }
            Mouse.SetCursor(Cursors.SizeAll);
            (e.UseDefaultCursors, e.Handled) = (false, true);
        };
        button.GiveFeedback += feedback;
        _dragging = true;
        var dropped = DragDropEffects.None;
        // Never "move": dropping a document somewhere must not take it away from its folder.
        try { dropped = DragDrop.DoDragDrop(button, data, DragDropEffects.Copy | DragDropEffects.Link); }
        finally
        {
            _dragging = false;
            button.GiveFeedback -= feedback;
            button.ReleaseMouseCapture();
            var by = _to - _from;
            var moved = dropped != DragDropEffects.None && _from >= 0 && by != 0;
            if (!moved) Shift(_from);
            _from = _to = -1;
            Ui.Fade(button, 1, 160, 0, Animated);
            var id = tile.Game?.Id ?? tile.Item?.Id;
            if (moved && section is not null && id is not null) _hub.EditLayout(s => Layout.Arrange(s, section.Id, _tiles.Select(t => t.Game?.Id ?? t.Item?.Id).OfType<string>().ToList(), id, by));
            else if (_stale) Reload();
            _stale = false;
            Follow(IsMouseOver, force: true);
        }
    }

    private bool Sorting(Point at)
    {
        if (!_dragging || _from < 0) return false;
        var tray = _a.Bounds;
        tray.Inflate(10, 10);
        return tray.Contains(at);
    }

    /// <summary>Makes room for the dragged tile under the pointer, and turns the lines when it reaches an edge.</summary>
    private void Sort(DragEventArgs e)
    {
        var along = _sideways ? e.GetPosition(_tray).X : e.GetPosition(_tray).Y;
        var edge = 20 * S;
        var turn = along < edge ? -1 : along > (_sideways ? _tray.Width : _tray.Height) - edge ? 1 : 0;
        var now = Environment.TickCount64;
        if (turn == 0) _turnAt = now + 350;
        else if (now >= _turnAt) { _turnAt = now + 450; ScrollTo(_first + turn); }

        var at = e.GetPosition(_sheet);
        int column = (int)Math.Floor((at.X + _cell.GapX / 2) / (_cell.W + _cell.GapX)), row = (int)Math.Floor((at.Y + _cell.GapY / 2) / (_cell.H + _cell.GapY));
        var line = Math.Clamp(_sideways ? column : row, _first, _first + Shown - 1);
        var place = Math.Clamp(_sideways ? row : column, 0, PerLine - 1);
        // The last tile is the button.
        Shift(Math.Clamp(line * PerLine + place, 0, _tiles.Count - 2));
    }

    private void Shift(int to)
    {
        if (_from < 0 || to == _to) return;
        Sounds.Play(Cue.Tick);
        _to = to;
        foreach (var (i, tile) in _made)
        {
            var at = Seat(i);
            Slide(tile, Canvas.LeftProperty, at.X);
            Slide(tile, Canvas.TopProperty, at.Y);
        }

        void Slide(FrameworkElement tile, DependencyProperty side, double end)
        {
            if (Animated) tile.BeginAnimation(side, new DoubleAnimation(end, TimeSpan.FromMilliseconds(200)) { EasingFunction = Ui.Ease });
            else tile.SetValue(side, end);
        }
    }

    /// <summary>Where a tile goes, counting the room made for the one being dragged.</summary>
    private Point Seat(int index)
    {
        var at = index == _from ? _to : index > _from && index <= _to && _from >= 0 ? index - 1 : index < _from && index >= _to ? index + 1 : index;
        var (column, row) = _sideways ? (at / PerLine, at % PerLine) : (at % PerLine, at / PerLine);
        return new Point(column * (_cell.W + _cell.GapX), row * (_cell.H + _cell.GapY));
    }

    private static async Task DrawGameAsync(Grid place, HubGame game, Size size, double s)
    {
        var card = new Border { Width = size.Width, Height = size.Height, CornerRadius = new CornerRadius(9 * s) }.Paint(Border.BackgroundProperty, "GlassFill");
        place.Children.Insert(0, card);
        if (await Images.LoadAsync(game.Artwork.Cover, (int)(size.Width * 2)) is { } image)
        {
            var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze();
            card.Background = brush;
            if (game.State is InstallState.NotInstalled or InstallState.Broken) card.Opacity = 0.55;
            return;
        }
        // Without a cover, the game keeps its icon and its name on a card of its own colour.
        var accent = await Images.AccentAsync(game.Artwork);
        card.Background = Ui.Frozen(new LinearGradientBrush(Images.Mix(Color.FromRgb(0x18, 0x1B, 0x22), accent, 0.45), Color.FromRgb(0x18, 0x1B, 0x22), 90));
        var name = new TextBlock
        {
            Text = game.Title, FontFamily = Widgets.Sans, FontSize = 10.5 * s, FontWeight = FontWeights.Medium, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 42 * s, Margin = new Thickness(5 * s, 0, 5 * s, 7 * s),
        };
        DockPanel.SetDock(name, Dock.Bottom);
        var stack = new DockPanel { Children = { name } };
        card.Child = stack;
        if (await Images.LoadAsync(game.Artwork.IconSource, 128) is { } icon) stack.Children.Add(Picture(icon, size.Width * 0.52));
    }

    private static async Task DrawItemAsync(Grid place, HubItem item, Size size, double s)
    {
        var side = Math.Min(size.Width, size.Height);
        var image = await Pictures.ForAsync(item, (int)(size.Height * 1.6));
        if (image is null)
        {
            var plate = new Border { Width = side, Height = side, CornerRadius = new CornerRadius(12 * s), Child = Widgets.Label(item.Title[..1].ToUpperInvariant(), side * 0.4, Brushes.White) };
            plate.Paint(Border.BackgroundProperty, "GlassFill2");
            place.Children.Insert(0, plate);
        }
        else if (Pictures.IsSheet(item, image))
        {
            var scale = Math.Min(size.Width / image.PixelWidth, size.Height / image.PixelHeight);
            var brush = new ImageBrush(image) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze();
            place.Children.Insert(0, new Border { Width = image.PixelWidth * scale, Height = image.PixelHeight * scale, CornerRadius = new CornerRadius(4 * s), Background = brush });
        }
        else place.Children.Insert(0, Picture(image, side));
        if (item.Missing) place.Children[0].Opacity = 0.45;
    }

    private static Image Picture(ImageSource source, double side)
    {
        var image = new Image { Source = source, Width = side, Height = side, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    private void Select(int index)
    {
        if (_selected == index) return;
        Grow(_selected, 1);
        _selected = index;
        if (index >= 0) Sounds.Play(Cue.Brush);
        Grow(index, _cell.Named ? 1.06 : 1.09);
        _message.Stop();
        Describe();
    }

    private void Grow(int index, double to)
    {
        if (Flows) return;
        if (!_made.TryGetValue(index, out var tile) || ((tile as Button)?.Content is DockPanel d ? d.Children[1] : (tile as Button)?.Content) is not Grid { RenderTransform: ScaleTransform scale }) return;
        foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            if (Animated) scale.BeginAnimation(p, new DoubleAnimation(to, TimeSpan.FromMilliseconds(200)) { EasingFunction = Ui.Ease });
            else { scale.BeginAnimation(p, null); scale.SetValue(p, to); }
        }
    }

    /// <summary>The line of text: what is under the pointer, or how to go on when there is nothing.</summary>
    public void Describe()
    {
        if (!_open || _message.IsEnabled) return;
        _caption.FontSize = 15 * S;
        (_caption.TextAlignment, _caption.TextWrapping) = Upright ? (TextAlignment.Left, TextWrapping.Wrap) : (TextAlignment.Center, TextWrapping.NoWrap);
        _caption.Inlines.Clear();
        if (_selected >= 0 && _selected < _tiles.Count)
        {
            var tile = _tiles[_selected];
            var detail = tile.Detail;
            if (tile.Game is { } game)
            {
                game = _hub.Find(game.Id) ?? game;
                var running = _hub.IsRunning(game.Id);
                detail = Text.State(game, running) is { Length: > 0 } state ? state : game.Artwork.Cover is null ? L.T("Clic derecho para elegir su carátula") : game.LastPlayed is null ? Text.Platform(game.Platform) : Text.Last(game.LastPlayed);
            }
            _caption.Inlines.Add(tile.Title);
            if (detail.Length > 0) Soft((Upright ? "\n" : "   ") + detail);
        }
        else if (_searching && _box.Text.Trim() is { Length: > 0 } text) Soft(_tiles.Count == 0 ? L.F($"Nada coincide con «{text}»") : "");
        else if (_searching) Soft(L.T("Escribe para buscar en todas las pestañas"));
        else if (_page is not null) Soft(_page.Hint);
        else if (Current is { Kind: SectionKind.Items } && _tiles.Count == 1) Soft(_hub.ItemErrors.Count > 0 ? L.T("Está vacía o no se encuentra su carpeta") : L.T("Arrastra aquí lo que quieras tener a mano"));

        void Soft(string words)
        {
            var run = new System.Windows.Documents.Run(words) { FontWeight = FontWeights.Normal };
            // Opening may turn the glass from dark to light with this already written: its ink has to turn too.
            run.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "GlassSoft");
            _caption.Inlines.Add(run);
        }
    }

    /// <summary>In the line under its things, or on its own over the screen while that line is not in view.</summary>
    public void Say(string message)
    {
        if (!_open || _bare) { _hub.Notify(message); return; }
        _message.Stop();
        _caption.Inlines.Clear();
        _caption.Inlines.Add(message);
        _message.Start();
    }

    private void OnWheel(int delta)
    {
        if (!_open || TotalLines <= Shown) return;
        if (Flows) { _flow.Push(delta / 120.0); Glimpse(); return; }
        if (Math.Sign(delta) != Math.Sign(_wheel)) _wheel = 0;
        _wheel += delta;
        var lines = _wheel / 120;
        _wheel -= lines * 120;
        if (lines != 0) ScrollTo(_first + lines);
    }

    /// <summary>A line of tiles goes by: each one is heard, higher forwards than backwards and softer the faster they come.</summary>
    private void Passed(int line)
    {
        var now = Environment.TickCount64;
        Sounds.Play(Cue.Tick, Math.Clamp((now - _passedAt) / 160.0, 0.45, 1), line > _first ? 1.04 : 0.95);
        _passedAt = now;
    }

    private long _passedAt;

    private void ScrollTo(int line)
    {
        line = Math.Clamp(line, 0, Math.Max(0, TotalLines - Shown));
        if (line == _first) return;
        if (Flows) { _flow.GoTo(line * LineStep); return; }
        Passed(line);
        _first = line;
        Make(animate: false, 0);
        var to = -line * LineStep;
        var axis = _sideways ? TranslateTransform.XProperty : TranslateTransform.YProperty;
        if (Animated) _scroll.BeginAnimation(axis, new DoubleAnimation(to, TimeSpan.FromMilliseconds(260)) { EasingFunction = Ui.Ease });
        else { _scroll.BeginAnimation(axis, null); _scroll.SetValue(axis, to); }
        PlaceThumb(_a.Bounds);
        Glimpse();
    }

    // ---- Doing things ----

    private void Launch(Tile tile)
    {
        if (tile.Act is { } act) { act(); return; }
        if (tile.Glyph == Ui.GridIcon) { CloseNow(); _desk.OpenLibrary(); return; }
        if (tile.Glyph is not null) { if (Current is { } section) Pop(Menus.Add(_desk, section), _made.GetValueOrDefault(_tiles.IndexOf(tile)) ?? (UIElement)_tray); return; }
        if (tile.Game is { } game)
        {
            game = _hub.Find(game.Id) ?? game;
            if (game.State == InstallState.Broken) { CloseNow(); _desk.OpenLibrary(game.Id); return; }
            if (_hub.Launch(game)) _ = StepAsideAsync();
        }
        else if (tile.Item is { } item) _ = OpenAsync(item);
    }

    private async Task OpenAsync(HubItem item)
    {
        Say(L.F($"Abriendo {item.Title}…"));
        Sounds.Play(Cue.Launch, 0.7);
        // The shell can take its time with network paths and large programs.
        if (await Task.Run(() => ItemLauncher.Open(item)) is { } error) { _hub.Notify(error); return; }
        await StepAsideAsync();
    }

    private async Task StepAsideAsync()
    {
        await Task.Delay(700);
        if (_handle != 0) CloseNow();
    }

    private void CloseNow()
    {
        if (_searching) { EndSearch(close: true); return; }
        SetOpen(false);
        if (!_pinned) return;
        StopWriting();
        Follow(IsMouseOver, force: true);
    }

    private void Copy(HubItem item)
    {
        try
        {
            Clipboard.SetFileDropList(new StringCollection { item.Path });
            Say(L.F($"Copiado: {item.Title}. Pégalo donde lo necesites"));
        }
        catch (COMException) { Say(L.T("Otro programa está usando el portapapeles. Inténtalo de nuevo")); }
    }

    private void BarMenu()
    {
        var menu = Ui.Menu();
        menu.Item(L.T("Buscar"), BeginSearch);
        Menus.Kinds(menu.Item(L.T("Nueva pestaña")), NewSection);
        menu.Item(L.T("Abrir la biblioteca de juegos"), () => _desk.OpenLibrary());
        if (_open && !_searching && Current is { } section && !BarPage.Suits(section)) Menus.SortBy(menu, _hub, section);
        menu.Item(L.T("Volver a leer juegos y carpetas"), () => { _ = _hub.RescanAsync(); _ = _hub.RescanItemsAsync(); });
        menu.Line();
        menu.Item(L.T("Mantener abierta"), TogglePin, ticked: _pinned);
        menu.Item(L.T("Siempre visible"), ToggleOnTop, ticked: Config.OnTop);
        menu.Item(L.T("Mover las barras…"), _desk.Arrange);
        menu.Item(L.T("Personalizar el hub…"), () => _desk.Personalize(_id));
        menu.Item(L.T("Configuración…"), _desk.Configure);
        menu.Item(L.T("Cerrar Desklean"), Application.Current.Shutdown);
        Pop(menu, _root);
    }

    public void Pop(ContextMenu? menu, UIElement at)
    {
        if (menu is null) return;
        _held++;
        menu.Closed += (_, _) => { _held--; Follow(IsMouseOver, force: true); };
        menu.Pop(at);
    }

    // ---- Opening and closing ----

    private bool InZone(Point p)
    {
        if (!_open) { var r = _a.Bounds; r.Inflate(8, 8); return r.Contains(p); }
        Rect a = _a.Bounds, b = _b.Bounds;
        a.Inflate(16, 16);
        b.Inflate(16, 16);
        return a.Contains(p) || b.Contains(p);
    }

    /// <summary>Waits a moment before reacting, so that crossing the bar on the way elsewhere does nothing.</summary>
    private void Follow(bool inside, bool force = false)
    {
        if (_carried || _desk.IsArranging) return;
        if (_quiet) inside = false;
        if (inside == _wanted && !force) return;
        _wanted = inside;
        _hover.Stop();
        // A pinned bar does not open or close, but it does come forward and go back.
        if (inside == _open && !_pinned || inside && !_open && _hub.Settings.OpenOnClick) return;
        // The still is renewed while the bar waits, so that nothing changes once it is moving.
        if (inside) Refresh();
        _hover.Interval = TimeSpan.FromMilliseconds(inside ? 80 : 360);
        _hover.Start();
    }

    private void Refresh()
    {
        if (!_doubt && !_retake && DateTime.UtcNow - _takenAt > TimeSpan.FromSeconds(4)) Retake();
    }

    private void SetOpen(bool open)
    {
        if (open == _open || !open && _pinned) return;
        _formerGlass = _a.Bounds;
        if (_b.W > 1) _formerGlass.Union(_b.Bounds);
        _shapedAt = Environment.TickCount64;
        if (!open) StopWriting();
        _open = open;
        _bare = open && _pinned && !Attended;
        _selector.IsHitTestVisible = !_bare;
        // A bar that was left open does not greet anyone when the program starts.
        if (!_bare) Sounds.Play(!open ? Cue.Close : Animated ? Cue.Open : Cue.Tab);
        _after.Stop();
        if (open)
        {
            Order();
            Forget();
            foreach (var e in new UIElement[] { _tray, _caption, _selector }) e.Visibility = Visibility.Visible;
            _first = 0;
            _tiles = [];
            _message.Stop();
            Fill(animate: false);
            foreach (var tile in _made.Values) _sheet.Children.Remove(tile);
            _made.Clear();
            _flow.Clear();
            Make(animate: true, 200);
            // They come in rolling, as if the wheel had just brought them.
            if (Flows) _flow.Enter(0.14);
            // A look at how much more there is.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Glimpse);
            Refresh();
            LookBehind();
            Trust();
            _ = _hub.RescanItemsAsync(TimeSpan.FromMinutes(1));
        }
        else
        {
            Arrange(animate: true);
            Forget();
            _after.Start();
        }
        Ui.Fade(_rest, open ? 0 : 1, open ? 120 : 240, open ? 0 : 130, Animated);
        Ui.Fade(_tray, open ? 1 : 0, open ? 200 : 110, open ? 60 : 0, Animated);
        if (!open) Ui.Fade(_thumb, 0, 110, 0, Animated);
        foreach (var e in new UIElement[] { _caption, _selector }) Ui.Fade(e, open && !_bare ? 1 : 0, open ? 240 : 110, open ? 190 : 0, Animated);
    }

    private void Settle()
    {
        _after.Stop();
        if (_open) return;
        foreach (var e in new UIElement[] { _tray, _thumb, _caption, _selector }) e.Visibility = Visibility.Hidden;
        foreach (var tile in _made.Values) _sheet.Children.Remove(tile);
        _made.Clear();
        _flow.Clear();
        _tiles = [];
        DropPage();
        Order();
        LookBehind();
        Trust();
        _desk.TidySoon();
    }

    /// <summary>
    /// At rest the bar lies under every window, and so does a pinned one that nobody is using; open, or while Windows shows the desktop, it is on top.
    /// The library always slides over it, never behind its glass.
    /// </summary>
    public void Order()
    {
        _ordering = true;
        _raised = Raised;
        Native.SetWindowPos(_handle, !_raised ? Native.HWND_BOTTOM : _desk.Front != 0 ? _desk.Front : Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        _ordering = false;
    }

    // What it was last asked to be.
    private bool _raised;
    private bool Raised => _open && (!_pinned || Attended) || _carried || _desk.IsArranging || _desk.ShowingDesktop || Config.OnTop && !Hushed;

    /// <summary>Puts the bar back in its place if Windows left it in another: behind the desktop, above all.</summary>
    public void Stay()
    {
        if (_handle == 0 || !IsVisible || _desk.Front != 0) return;
        if (_raised != Native.IsTopmost(_handle) || _desk.ShowingDesktop && Native.DesktopCovers(_handle)) Order();
    }

    // ---- Search ----

    public void BeginSearch()
    {
        if (_searching) { EndSearch(close: true); return; }
        StopWriting();
        _searching = true;
        _box.Text = "";
        BuildSelector();
        SetOpen(true);
        Fill(animate: false);
        TakeKeyboard();
        _box.Focus();
        _ = FindProgramsAsync();
    }

    private async Task FindProgramsAsync()
    {
        // Whoever types faster than the disk sees them join what is already there.
        if (await _hub.FindProgramsAsync() && Finding && _open) { var at = _selected; Fill(animate: false); if (at >= 0 && at < _tiles.Count) Select(at); }
    }

    /// <summary>The bar only takes the keyboard to search or to write on a page.</summary>
    private void TakeKeyboard()
    {
        var style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE, style & ~(nint)Native.WS_EX_NOACTIVATE);
        if (_pinned) Stack();
        Activate();
        Native.SetForegroundWindow(_handle);
    }

    private void LeaveKeyboard()
    {
        var style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE, style | (nint)Native.WS_EX_NOACTIVATE);
        Keyboard.ClearFocus();
    }

    /// <summary>Someone is about to write on the page: the bar stays open until they press Escape or click elsewhere.</summary>
    public void Listen()
    {
        if (_writing) return;
        if (_searching) EndSearch(close: false);
        _writing = true;
        TakeKeyboard();
    }

    /// <summary>The page is being used without writing: its shortcuts should work.</summary>
    public void Hear()
    {
        if (_writing || _hearing || _searching) return;
        _hearing = true;
        TakeKeyboard();
    }

    private void StopWriting()
    {
        if (!_writing && !_hearing) return;
        _writing = _hearing = false;
        LeaveKeyboard();
    }

    private void EndSearch(bool close)
    {
        if (!_searching) return;
        _searching = false;
        LeaveKeyboard();
        _box.Text = "";
        BuildSelector();
        if (close && !_pinned) { _wanted = false; SetOpen(false); }
        else { Fill(animate: true); Follow(IsMouseOver, force: true); }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!_open) return;
        var by = e.Key switch { Key.Left when _box.CaretIndex == 0 || _selected > 0 => -1, Key.Right when _box.CaretIndex == _box.Text.Length => 1, Key.Up => -_columns, Key.Down => _columns, _ => 0 };
        if (e.Key == Key.Escape) { CloseNow(); e.Handled = true; }
        else if (e.Key == Key.Enter && _box.IsKeyboardFocused) { if (_selected >= 0 && _selected < _tiles.Count) Launch(_tiles[_selected]); e.Handled = true; }
        else if (by != 0 && _box.IsKeyboardFocused && _tiles.Count > 0)
        {
            var to = Math.Clamp(_selected + by, 0, _tiles.Count - 1);
            var line = to / _columns;
            if (line < _first) ScrollTo(line); else if (line >= _first + _lines) ScrollTo(line - _lines + 1);
            Select(to);
            e.Handled = true;
        }
    }

    // ---- Dropping files ----

    private void OnDrag(object sender, DragEventArgs e)
    {
        if (Sorting(e.GetPosition(_root)))
        {
            (e.Effects, e.Handled) = (DragDropEffects.Link, true);
            Sort(e);
            return;
        }
        var ok = !_dragging && e.Data.GetDataPresent(DataFormats.FileDrop) && Current is not null && _page is null;
        e.Effects = ok ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
        if (!ok) return;
        _wanted = true;
        _hover.Stop();
        SetOpen(true);
        if (_bare) Stack();
        if (Current is { } section && !_message.IsEnabled) Say(L.F($"Suelta para añadir a {section.Name}"));
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        // The tile itself knows where it ended up.
        if (_dragging) e.Effects = Sorting(e.GetPosition(_root)) ? DragDropEffects.Link : DragDropEffects.None;
        if (_dragging || Current is not { } section || e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        Menus.Receive(_desk, section, files);
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case Native.WM_MOUSEACTIVATE when !_searching && !_writing:
                handled = true;
                return Native.MA_NOACTIVATE;
            case Native.WM_MOUSEHWHEEL when IsMouseOver:
                OnWheel((short)(wParam >> 16));
                handled = true;
                break;
            case Native.WM_WINDOWPOSCHANGING when !_ordering:
                // Nothing but this class may move the bar up in the stack.
                var pos = Marshal.PtrToStructure<Native.WINDOWPOS>(lParam);
                pos.flags |= Native.SWP_NOZORDER;
                Marshal.StructureToPtr(pos, lParam, false);
                break;
        }
        return 0;
    }

    protected override void OnClosed(EventArgs e)
    {
        _hub.GamesChanged -= Reload;
        _hub.ItemsChanged -= Reload;
        _hub.RunningChanged -= Describe;
        _desk.Pulse.Changed -= OnPulse;
        foreach (var t in new[] { _hover, _after, _message, _glimpse }) t.Stop();
        DropPage();
        if (_carried) { CompositionTarget.Rendering -= Carry; _magnets?.Close(); _tag?.Close(); Mouse.OverrideCursor = null; _carried = false; }
        _handle = 0;
        base.OnClosed(e);
    }
}
