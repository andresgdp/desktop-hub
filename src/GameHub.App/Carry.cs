using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GameHub.Core;

namespace GameHub.App;

/// <summary>Moving a bar with the mouse, and taking tabs from one bar to another.</summary>
public sealed partial class DockWindow
{
    // Over everything in the bar while the bars are being arranged, so that any part of it can be taken.
    private readonly Border _veil = new() { Visibility = Visibility.Hidden, BorderThickness = new Thickness(2), Cursor = Cursors.SizeAll, Background = Ui.Brush(Color.FromArgb(0x14, 255, 255, 255)) };
    private readonly Stopwatch _carryClock = new();
    private Point? _pressed;
    // Left alone after being moved, until the pointer leaves: otherwise it would open where it was just dropped.
    private bool _quiet;
    private bool _letGo, _called;
    private Vector _grab, _drive;
    // The monitor under the hand, where it would stay.
    private Display _ground = Displays.Primary;
    private Point _spotAt, _home, _aim;
    private int? _column, _row;
    private double _lastFrame, _letGoAt;
    private WallSheet? _wall;
    private Magnets? _magnets;
    private DragTag? _tag;
    private DockWindow? _onto;
    private double _overSince;

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;
    private Point Pointer => (Point)((Vector)Native.Cursor() / Dpi);
    /// <summary>The monitor it is on, and the part of it that is free for the bars, in the units of this window.</summary>
    public Display Home => Displays.Named(Config.Screen);
    private Rect Area => Home.Area(Dpi);
    /// <summary>The main pane on the screen, in pixels: each bar may be on a monitor with another scale.</summary>
    public Rect Shape => Placed(_a.Bounds);
    private Rect Placed(Rect r) => new((Left + r.X) * Dpi, (Top + r.Y) * Dpi, r.Width * Dpi, r.Height * Dpi);
    public string Id => _id;

    /// <summary>True when that point of the screen, in pixels, is over the bar as it is now.</summary>
    public bool Covers(Point p)
    {
        if (_b.W > 1 && Placed(_b.Bounds).Contains(p)) return true;
        return Shape.Contains(p);
    }

    /// <summary>Makes a piece of the bar move all of it when dragged. A plain click does <paramref name="click"/>.</summary>
    private void Grab(FrameworkElement piece, Action? click)
    {
        piece.MouseLeftButtonDown += (_, e) =>
        {
            if (_sizing || _carried) return;
            _pressed = Native.Cursor();
            piece.CaptureMouse();
            e.Handled = true;
        };
        piece.MouseMove += (_, _) =>
        {
            if (_pressed is { } from && !_carried && piece.IsMouseCaptured && (Native.Cursor() - from).Length > 6 * Dpi) BeginCarry();
        };
        piece.MouseLeftButtonUp += (_, _) =>
        {
            if (_pressed is null) return;
            var clicked = !_carried;
            _pressed = null;
            piece.ReleaseMouseCapture();
            if (clicked) click?.Invoke();
        };
        piece.LostMouseCapture += (_, _) => { _pressed = null; if (_carried && !_letGo) LetGo(back: false); };
    }

    /// <summary>All the bars can be taken from anywhere, and none opens.</summary>
    public void Arranging(bool yes)
    {
        _hover.Stop();
        _wanted = false;
        if (yes)
        {
            if (_searching) EndSearch(close: true);
            StopWriting();
            SetOpen(false);
        }
        _veil.Visibility = yes ? Visibility.Visible : Visibility.Hidden;
        Stack();
        Arrange(animate: true);
        if (!yes) Follow(IsMouseOver, force: true);
    }

    public void Mark(bool chosen) => _veil.Paint(Border.BorderBrushProperty, chosen ? "GlassInk" : "GlassFill2");

    private void BeginCarry()
    {
        if (_searching) EndSearch(close: false);
        StopWriting();
        _hover.Stop();
        (_carried, _letGo, _called, _wanted, _onto) = (true, false, false, false, null);
        _home = new Point(Left, Top);
        _ground = Home;
        Mouse.OverrideCursor = Cursors.SizeAll;
        // It is carried closed, in the hand, and not with everything it holds.
        if (_open && !_pinned) SetOpen(false);
        Stack();
        Trust();
        var from = Pointer - new Point(Left + _a.X, Top + _a.Y);
        _grab = new Vector(Math.Clamp(from.X, -_a.W * 0.8, _a.W * 0.8), Math.Clamp(from.Y, -_a.H * 0.8, _a.H * 0.8));
        (_spotAt, _drive) = (_home, default);
        if (Animated) _magnets = new Magnets(_shot?.LightColor ?? Colors.White);
        _desk.Choose(_id);
        _ = UnrollAsync();
        _carryClock.Restart();
        _lastFrame = 0;
        CompositionTarget.Rendering += Carry;
    }

    /// <summary>Has the whole wallpaper ready, so that the edge keeps bending it while the bar moves.</summary>
    private async Task UnrollAsync()
    {
        do
        {
            var screen = _ground.Bounds;
            var engine = _drifts && Clear ? Wallpaper.Source(screen) : 0;
            if (await WallSheet.TakeAsync(engine, screen, Look.Blur) is { } sheet && _carried)
            {
                _wall = sheet;
                _glass.Follow(sheet.Behind(Around_()));
                Trust();
            }
            // Over another monitor there is another wallpaper.
            while (engine == 0 && _carried && _ground.Bounds == screen) await Task.Delay(120);
            if (engine != 0) await Task.Delay(80);
        }
        while (_carried);
    }

    private void Carry(object? sender, EventArgs e)
    {
        var time = _carryClock.Elapsed.TotalSeconds;
        var step = Math.Min(0.032, time - _lastFrame);
        if (step <= 0) return;
        _lastFrame = time;
        if (!_letGo) _ground = Displays.At(Native.Cursor());
        var area = _ground.Area(Dpi);
        var size = _a.Bounds.Size;
        if (!_letGo)
        {
            if (Native.EscapePressed()) { LetGo(back: true); return; }
            var p = Pointer;
            var at = p - _grab;
            var before = (_column, _row);
            (_aim.X, _column) = Layout.Snap(at.X, size.Width, area.Left, area.Right, Config.Gap, Magnets.Reach);
            (_aim.Y, _row) = Layout.Snap(at.Y, size.Height, area.Top, area.Bottom, Config.Gap, Magnets.Reach);
            // The place catches it.
            if (_column is not null && _column != before._column || _row is not null && _row != before._row) Sounds.Play(Cue.Snap);
            LookForHub(time);
        }
        // Held by a place it swings into it; loose, it follows the hand.
        var held = _letGo || _column is not null || _row is not null;
        var goal = _aim - new Vector(_a.X, _a.Y);
        if (Animated)
        {
            for (var i = 0; i < 2; i++)
            {
                var (kx, cx) = held && _column is not null || _letGo ? (620.0, 33.0) : (3600.0, 118.0);
                var (ky, cy) = held && _row is not null || _letGo ? (620.0, 33.0) : (3600.0, 118.0);
                _drive.X += ((goal.X - _spotAt.X) * kx - _drive.X * cx) * step / 2;
                _drive.Y += ((goal.Y - _spotAt.Y) * ky - _drive.Y * cy) * step / 2;
                _spotAt += _drive * step / 2;
            }
        }
        else (_spotAt, _drive) = (goal, default);
        var dpi = Dpi;
        Native.SetWindowPos(_handle, 0, (int)Math.Round(_spotAt.X * dpi), (int)Math.Round(_spotAt.Y * dpi), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        if (_wall is not null) _glass.Follow(_wall.Behind(Around_()));
        var bar = new Rect(_spotAt.X + _a.X - size.Width / 2, _spotAt.Y + _a.Y - size.Height / 2, size.Width, size.Height);
        _magnets?.Follow(_letGo || _onto is not null ? null : bar, area, dpi, Config.Gap, step);
        _tag?.Follow();
        if (_letGo && (time - _letGoAt > 0.7 || (goal - _spotAt).Length < 0.4 && _drive.Length < 8 && (_magnets?.Still ?? true))) Land();
    }

    /// <summary>A separate bar held for a moment over another one goes into it.</summary>
    private void LookForHub(double time)
    {
        var over = _id == "main" ? null : _desk.HubAt(Native.Cursor(), except: this);
        if (over != _onto) { (_onto, _overSince) = (over, time); if (over is null) { _tag?.Close(); _tag = null; } }
        if (over is null || _tag is not null || time - _overSince < 0.35) return;
        _tag = new DragTag(null, "");
        _tag.Say(L.F($"Suelta para meterla en {over.Called}"));
    }

    /// <summary>What to call this bar when talking about it.</summary>
    public string Called => _id == "main" ? L.T("el hub") : $"«{Sections.FirstOrDefault()?.Name}»";

    private void LetGo(bool back)
    {
        (_letGo, _called, _letGoAt) = (true, back, _carryClock.Elapsed.TotalSeconds);
        Mouse.OverrideCursor = null;
        Sounds.Play(back ? Cue.Undo : Cue.Drop);
        if (back) (_aim, _onto) = (_home + new Vector(_a.X, _a.Y), null);
        // Over another hub without having waited for it, it is only passing.
        if (_tag is null) _onto = null;
        _tag?.Close();
        _tag = null;
        if (back) Mouse.Capture(null);
    }

    private void Land()
    {
        CompositionTarget.Rendering -= Carry;
        _magnets?.Close();
        _magnets = null;
        var onto = _onto;
        (_onto, _quiet) = (null, true);
        if (!_called && onto is not null && _hub.Settings.Docks.Any(d => d.Id == onto._id))
        {
            _carried = false;
            var name = Sections.FirstOrDefault()?.Name;
            var ids = _hub.Settings.Sections.Where(s => s.DockId == _id).Select(s => s.Id).ToList();
            // This window goes away with it.
            _hub.EditLayout(s => ids.ForEach(id => Layout.Join(s, id, onto._id)));
            onto.Say(L.F($"«{name}» ahora está aquí"));
            _desk.TellMoved();
            return;
        }
        var area = _ground.Area(Dpi);
        var size = _a.Bounds.Size;
        var bar = new Rect(_aim.X - size.Width / 2, _aim.Y - size.Height / 2, size.Width, size.Height);
        _landing = true;
        _hub.ChangeSettings(_ =>
        {
            _carried = false;
            if (_called) return;
            Config.Screen = _ground.Primary ? null : _ground.Id;
            Layout.Drop(Config, _column, _row, (bar.Left - area.Left) / area.Width, (bar.Top - area.Top) / area.Height, (bar.Right - area.Left) / area.Width, (bar.Bottom - area.Top) / area.Height);
        });
        _landing = false;
        Stack();
        Retake();
        Trust();
        _desk.TellMoved();
    }

    // ---- Tabs ----

    /// <summary>A tab dragged out of its bar gets one of its own there; over another bar it goes into it, and over its own it changes place.</summary>
    private void Pull(Button tab, HubSection section)
    {
        Point? pressed = null;
        tab.PreviewMouseLeftButtonDown += (_, _) => pressed = Native.Cursor();
        tab.PreviewMouseLeftButtonUp += (_, _) => pressed = null;
        tab.PreviewMouseMove += (_, e) =>
        {
            if (pressed is not { } from || e.LeftButton != MouseButtonState.Pressed || (Native.Cursor() - from).Length < 9 * Dpi) return;
            pressed = null;
            _ = PullAsync(section);
        };
    }

    private async Task PullAsync(HubSection section)
    {
        if (_dragging || !_selector.CaptureMouse()) return;
        _held++;
        var tag = new DragTag(Signs.For(section), section.Name);
        Mouse.OverrideCursor = Cursors.Hand;
        var ended = new TaskCompletionSource<bool>();
        MouseButtonEventHandler up = (_, _) => ended.TrySetResult(true);
        MouseEventHandler lost = (_, _) => ended.TrySetResult(false);
        _selector.PreviewMouseLeftButtonUp += up;
        _selector.LostMouseCapture += lost;
        // The hub never stays without tabs: it would go away.
        var last = !Menus.CanLeave(_hub, section);
        var leaves = !last && !(_id != "main" && _hub.Settings.Sections.Count(s => s.DockId == _id) == 1);
        DockWindow? onto = null;
        void Look(object? sender, EventArgs e)
        {
            if (Native.EscapePressed()) { ended.TrySetResult(false); return; }
            onto = _desk.HubAt(Native.Cursor(), except: null);
            tag.Say(onto == this ? L.T("Arrástrala fuera para separarla") : onto is not null && !last ? L.F($"Suelta para meterla en {onto.Called}") : leaves ? L.T("Suelta para dejarla aquí, en su propia barra") : L.T("Es la única pestaña de esta barra"));
        }
        CompositionTarget.Rendering += Look;
        var dropped = await ended.Task;
        CompositionTarget.Rendering -= Look;
        _selector.PreviewMouseLeftButtonUp -= up;
        _selector.LostMouseCapture -= lost;
        _selector.ReleaseMouseCapture();
        Mouse.OverrideCursor = null;
        tag.Close();
        _held--;
        var at = Pointer;
        if (dropped)
        {
            if (onto is not null ? !last || onto == this : leaves) Sounds.Play(Cue.Drop);
            if (onto == this) Reorder(section, at);
            else if (onto is not null && last) { }
            else if (onto is not null) { var name = section.Name; _hub.EditLayout(s => Layout.Join(s, section.Id, onto._id)); onto.Say(L.F($"«{name}» ahora está aquí")); }
            else if (leaves) _hub.EditLayout(s =>
            {
                section.DockId = "main";
                var dock = Layout.Separate(s, section.Id);
                var ground = Displays.At((Point)((Vector)at * Dpi));
                dock.Screen = ground.Primary ? null : ground.Id;
                var area = ground.Area(Dpi);
                double w = 110 * dock.Size / 100, h = 64 * dock.Size / 100;
                var (x, column) = Layout.Snap(at.X, w, area.Left, area.Right, dock.Gap, 3 * Magnets.Reach);
                var (y, row) = Layout.Snap(at.Y, h, area.Top, area.Bottom, dock.Gap, 3 * Magnets.Reach);
                (dock.Edge, dock.X, dock.Y) = (DockEdge.Bottom, null, null);
                Layout.Drop(dock, column, row, (x - w / 2 - area.Left) / area.Width, (y - h / 2 - area.Top) / area.Height, (x + w / 2 - area.Left) / area.Width, (y + h / 2 - area.Top) / area.Height);
            });
            _desk.TellMoved();
        }
        Follow(IsMouseOver, force: true);
    }

    private void Reorder(HubSection section, Point at)
    {
        var tabs = (_selector.Children[0] as Panel)?.Children[0] as Panel;
        if (tabs is null) return;
        var order = Sections;
        var here = tabs.PointFromScreen(new Point(at.X * Dpi, at.Y * Dpi));
        var to = tabs.Children.OfType<Button>().Count(b => b.Tag as string != section.Id && b.TranslatePoint(new Point(b.ActualWidth / 2, b.ActualHeight / 2), tabs) is var c && (Upright ? c.Y < here.Y : c.X < here.X));
        var from = order.IndexOf(section);
        if (from < 0 || to == from || to >= order.Count) return;
        _hub.EditLayout(s => Layout.MoveSection(s, section.Id, s.Sections.IndexOf(order[to]) - s.Sections.IndexOf(section)));
    }

    // ---- Coming forward ----

    /// <summary>A game or a film fills its monitor: nobody is to see it.</summary>
    public bool Hushed => _desk.Filled is { } filled && filled == Home;

    /// <summary>Windows of other programs lie over it.</summary>
    public bool IsCovered => IsVisible && !_carried && !_desk.IsArranging && !Hushed && !(_open && Attended) && Native.Covered(_handle, Pixels(_a.Bounds));

    /// <summary>The pointer, in pixels, rests against the edge of the screen where this bar is. Where the taskbar is, that edge is its own.</summary>
    public bool AtEdge(Point p)
    {
        Rect all = Home.Whole(1), work = Home.Area(1), bar = Shape;
        if (!all.Contains(p)) return false;
        return Config.Edge switch
        {
            DockEdge.Top => p.Y < all.Top + 2 && work.Top == all.Top, DockEdge.Bottom => p.Y >= all.Bottom - 2 && work.Bottom == all.Bottom,
            DockEdge.Left => p.X < all.Left + 2 && work.Left == all.Left, _ => p.X >= all.Right - 2 && work.Right == all.Right,
        } && (Upright ? p.Y >= bar.Top && p.Y <= bar.Bottom : p.X >= bar.Left && p.X <= bar.Right);
    }

    /// <summary>Over the bar, or between it and its edge of the screen.</summary>
    public bool Reaches(Point p)
    {
        var all = Home.Whole(1);
        var zone = Shape;
        if (_b.W > 1) zone.Union(Placed(_b.Bounds));
        zone.Inflate(16 * Dpi, 16 * Dpi);
        zone.Union(Config.Edge switch
        {
            DockEdge.Top => new Point(zone.Left, all.Top), DockEdge.Bottom => new Point(zone.Left, all.Bottom),
            DockEdge.Left => new Point(all.Left, zone.Top), _ => new Point(all.Right, zone.Top),
        });
        return zone.Contains(p);
    }

    /// <summary>Opens over the windows without the pointer on it.</summary>
    public void Reveal()
    {
        (_quiet, _wanted) = (false, true);
        _hover.Stop();
        SetOpen(true);
        Stack();
    }

    public void Dismiss() => Follow(false, force: true);

    /// <summary>Opens with that tab, and stays until the user presses Escape or clicks elsewhere.</summary>
    public void Visit(string section)
    {
        if (_searching) EndSearch(close: false);
        ShowSection(section);
        Reveal();
        Listen();
    }

    public void RenewPage() => (_page as TasksPage)?.Renew();

    /// <summary>On a monitor with another scale, everything is measured again.</summary>
    protected override void OnDpiChanged(DpiScale before, DpiScale now)
    {
        base.OnDpiChanged(before, now);
        var by = before.DpiScaleX / now.DpiScaleX;
        if (_carried) (_spotAt, _home, _drive) = ((Point)((Vector)_spotAt * by), (Point)((Vector)_home * by), _drive * by);
        Dispatcher.BeginInvoke(() =>
        {
            if (_handle == 0 || _carried) return;
            Arrange(animate: false);
            Retake();
        });
    }

    /// <summary>Opens for a moment, to see what a change does.</summary>
    public async void Peek()
    {
        if (_carried || _desk.IsArranging) return;
        _held++;
        SetOpen(true);
        await Task.Delay(1900);
        _held--;
        if (_handle != 0) Follow(IsMouseOver, force: true);
    }
}
