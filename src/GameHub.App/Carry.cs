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
    /// <summary>The main pane on the screen.</summary>
    public Rect Shape { get { var r = _a.Bounds; r.Offset(Left, Top); return r; } }
    public string Id => _id;

    /// <summary>True when that point of the screen is over the bar as it is now.</summary>
    public bool Covers(Point p)
    {
        var a = Shape;
        if (_b.W > 1) { var b = _b.Bounds; b.Offset(Left, Top); if (b.Contains(p)) return true; }
        return a.Contains(p);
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
            var engine = _drifts && Clear ? Wallpaper.Source() : 0;
            if (await WallSheet.TakeAsync(engine, Look.Blur) is { } sheet && _carried)
            {
                _wall = sheet;
                _glass.Follow(sheet.Behind(Around_()));
                Trust();
            }
            if (engine == 0) return;
            await Task.Delay(80);
        }
        while (_carried);
    }

    private void Carry(object? sender, EventArgs e)
    {
        var time = _carryClock.Elapsed.TotalSeconds;
        var step = Math.Min(0.032, time - _lastFrame);
        if (step <= 0) return;
        _lastFrame = time;
        var area = SystemParameters.WorkArea;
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
            LookForHub(p, time);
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
        _magnets?.Follow(_letGo || _onto is not null ? null : bar, Config.Gap, step);
        _tag?.Follow();
        if (_letGo && (time - _letGoAt > 0.7 || (goal - _spotAt).Length < 0.4 && _drive.Length < 8 && (_magnets?.Still ?? true))) Land();
    }

    /// <summary>A separate bar held for a moment over another one goes into it.</summary>
    private void LookForHub(Point p, double time)
    {
        var over = _id == "main" ? null : _desk.HubAt(p, except: this);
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
        var area = SystemParameters.WorkArea;
        var size = _a.Bounds.Size;
        var bar = new Rect(_aim.X - size.Width / 2, _aim.Y - size.Height / 2, size.Width, size.Height);
        _landing = true;
        _hub.ChangeSettings(_ =>
        {
            _carried = false;
            if (!_called) Layout.Drop(Config, _column, _row, (bar.Left - area.Left) / area.Width, (bar.Top - area.Top) / area.Height, (bar.Right - area.Left) / area.Width, (bar.Bottom - area.Top) / area.Height);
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
            onto = _desk.HubAt(Pointer, except: null);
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
                var area = SystemParameters.WorkArea;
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
