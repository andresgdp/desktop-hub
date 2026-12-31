using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GameHub.App;

/// <summary>
/// Makes a line of covers move with weight. Each one hangs from its place by a spring: it stretches away when the
/// line is pushed, and swells with a small bounce as it passes under the pointer, more the faster it goes.
/// It works out only what is in view, and nothing at all once everything rests.
/// </summary>
public sealed class Flow
{
    private sealed class Piece
    {
        public readonly ScaleTransform Scale = new(1, 1);
        public readonly SkewTransform Lean = new();
        public readonly TranslateTransform Shift = new();
        public double Size = 0.82, SizeSpeed, Slip, SlipSpeed, Wait;
    }

    private readonly FrameworkElement _view;
    private readonly TranslateTransform _scroll;
    private readonly Func<Point?> _pointer;
    private readonly Dictionary<FrameworkElement, Piece> _pieces = [];
    private readonly Stopwatch _clock = new();
    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromMilliseconds(170) };
    private double _last, _at, _speed, _goal, _end, _hold, _step = 1;
    private bool _moving, _sideways;
    // Where the pointer was, and how briskly it has been moving, 0 to 1.
    private Point? _was;
    private double _stir;
    private Vector _hand;
    private Size _cell;

    /// <param name="view">What shows the covers; it does not move.</param>
    /// <param name="scroll">Moves all the covers inside of it.</param>
    /// <param name="pointer">Where the pointer is in the view, or null when it is not there.</param>
    public Flow(FrameworkElement view, TranslateTransform scroll, Func<Point?> pointer)
    {
        (_view, _scroll, _pointer) = (view, scroll, pointer);
        // Once the wheel stops, it comes to rest on a whole line.
        _rest.Tick += (_, _) => { _rest.Stop(); _goal = Math.Clamp(Math.Round(_goal / _step) * _step, 0, _end); Wake(); };
    }

    /// <summary>It is somewhere else, in pixels from the beginning.</summary>
    public event Action<double>? Moved;
    public double At => _at;

    public void Lay(bool sideways, Size cell, double step, double end)
    {
        (_sideways, _cell, _step, _end) = (sideways, cell, Math.Max(1, step), Math.Max(0, end));
        _goal = Math.Clamp(_goal, 0, _end);
    }

    public void Place(double at)
    {
        (_at, _goal, _speed) = (at, at, 0);
        Scroll();
    }

    public void Add(FrameworkElement tile)
    {
        var piece = new Piece();
        tile.RenderTransformOrigin = new Point(0.5, 0.5);
        tile.RenderTransform = new TransformGroup { Children = { piece.Scale, piece.Lean, piece.Shift } };
        _pieces[tile] = piece;
        Wake();
    }

    public void Clear()
    {
        _pieces.Clear();
        Stop();
        _rest.Stop();
        (_was, _hand, _stir, _hold) = (null, default, 0, 0);
    }

    /// <summary>The covers roll in from the beginning of the line and swell one after the other.</summary>
    /// <param name="wait">Seconds to let the bar open first.</param>
    public void Enter(double wait)
    {
        (_goal, _hold, _speed) = (Math.Clamp(_at, 0, _end), wait, 0);
        _at = _goal - _step * 2.4;
        Scroll();
        var i = 0;
        foreach (var (_, piece) in _pieces.OrderBy(p => _sideways ? Canvas.GetLeft(p.Key) : Canvas.GetTop(p.Key)))
        {
            (piece.Size, piece.SizeSpeed, piece.Wait) = (0.45, 0, wait + Math.Min(i++, 18) * 0.022);
            piece.Scale.ScaleX = piece.Scale.ScaleY = piece.Size;
        }
        Wake();
    }

    /// <param name="notches">Of the wheel; a touchpad gives fractions.</param>
    public void Push(double notches)
    {
        // A wheel that keeps turning gains way.
        var haste = 1 + 0.9 * Math.Min(1, Math.Abs(_speed) / 1600);
        _goal = Math.Clamp(_goal + notches * _step * haste, 0, _end);
        // Against the end it still gives a little.
        if (_goal == _at) _speed += Math.Sign(notches) * 260;
        _rest.Stop();
        _rest.Start();
        Wake();
    }

    public void GoTo(double at)
    {
        _goal = Math.Clamp(at, 0, _end);
        Wake();
    }

    public void Wake()
    {
        if (_moving) return;
        _moving = true;
        _clock.Restart();
        _last = 0;
        CompositionTarget.Rendering += Frame;
    }

    private void Stop()
    {
        if (!_moving) return;
        _moving = false;
        CompositionTarget.Rendering -= Frame;
    }

    private void Scroll()
    {
        if (_sideways) (_scroll.X, _scroll.Y) = (-_at, 0); else (_scroll.X, _scroll.Y) = (0, -_at);
    }

    private void Frame(object? sender, EventArgs e)
    {
        var time = _clock.Elapsed.TotalSeconds;
        var step = Math.Min(0.032, time - _last);
        if (step <= 0) return;
        _last = time;
        var before = _at;
        _hold = Math.Max(0, _hold - step);
        if (_hold == 0) for (var i = 0; i < 2; i++) Spring(ref _at, ref _speed, _goal, 95, 15.5, step / 2);
        var busy = Math.Abs(_goal - _at) > 0.1 || Math.Abs(_speed) > 1;
        if (!busy) (_at, _speed) = (_goal, 0);
        if (_at != before) { Scroll(); Moved?.Invoke(_at); }

        var pointer = _pointer();
        double length = Math.Max(1, _sideways ? _view.ActualWidth : _view.ActualHeight), reach = Math.Max(_cell.Width, _cell.Height) * 0.95;
        // Moving the pointer over them stirs them just as the wheel does.
        var hand = pointer is { } here && _was is { } there ? (here - there) / step : default;
        _was = pointer;
        _hand += (hand - _hand) * Math.Min(1, step * 16);
        var stir = Math.Min(1, _hand.Length / 1000);
        _stir += (stir - _stir) * Math.Min(1, step * (stir > _stir ? 22 : 4.5));
        if (_stir < 0.01) _stir = 0; else busy = true;
        double swell = 0.13 + 0.23 * Math.Max(_stir, Math.Min(1, Math.Abs(_speed) / 1500)), lean = _sideways ? Math.Clamp(-_speed * 0.0035, -6, 6) : 0;
        // They pull apart from the pointer, or from the middle when it is elsewhere.
        var hold = pointer is { } p ? _sideways ? p.X : p.Y : length / 2;
        foreach (var (tile, piece) in _pieces)
        {
            if (piece.Wait > 0) { piece.Wait -= step; busy = true; continue; }
            double x = Canvas.GetLeft(tile) + _cell.Width / 2 + _scroll.X, y = Canvas.GetTop(tile) + _cell.Height / 2 + _scroll.Y;
            var along = (_sideways ? x : y) - hold;
            // As on a wheel seen from the front: while it spins, what is far from the pointer falls away.
            var far = Math.Min(1, Math.Abs(along) / length * 1.4);
            double size = 1 - 0.16 * Math.Min(1, Math.Abs(_speed) / 1500) * far * far, push = 0;
            if (pointer is { } at)
            {
                double dx = x - at.X, dy = y - at.Y, close = Math.Exp(-(dx * dx + dy * dy) / (reach * reach));
                size += swell * close;
                // Those it brushes go along with it a little and swing back.
                push = Math.Clamp((_sideways ? _hand.X : _hand.Y) * 0.014, -11, 11) * close;
                // The neighbours make room.
                push += Math.Sign(along) * (1 - Math.Exp(-Math.Abs(along) / reach)) * swell * (_sideways ? _cell.Width : _cell.Height) * 0.42;
            }
            var drag = Math.Clamp(_speed * 0.05, -_step * 0.45, _step * 0.45) * Math.Min(1, Math.Abs(along) / length);
            for (var i = 0; i < 2; i++)
            {
                Spring(ref piece.Size, ref piece.SizeSpeed, size, 300, 17, step / 2);
                Spring(ref piece.Slip, ref piece.SlipSpeed, push + drag, 170, 15, step / 2);
            }
            if (Math.Abs(piece.Size - size) > 0.001 || Math.Abs(piece.SizeSpeed) > 0.01 || Math.Abs(piece.Slip - push - drag) > 0.05 || Math.Abs(piece.SlipSpeed) > 0.5) busy = true;
            piece.Scale.ScaleX = piece.Scale.ScaleY = piece.Size;
            piece.Lean.AngleX = lean;
            if (_sideways) piece.Shift.X = piece.Slip; else piece.Shift.Y = piece.Slip;
            Panel.SetZIndex(tile, (int)(piece.Size * 100));
        }
        if (!busy) Stop();
    }

    private static void Spring(ref double value, ref double speed, double goal, double stiff, double damp, double step)
    {
        speed += ((goal - value) * stiff - speed * damp) * step;
        value += speed * step;
    }
}

/// <summary>A line of made-up covers that shows what <see cref="Flow"/> does. It moves by itself until someone tries it.</summary>
public sealed class FlowDemo : Border
{
    private const double W = 66, H = 99, Gap = 14, Room = 26;
    private const int Count = 18;

    public FlowDemo()
    {
        var sheet = new Canvas();
        var scroll = new TranslateTransform();
        sheet.RenderTransform = scroll;
        var view = new Canvas { Height = H + 2 * Room, ClipToBounds = true, Background = Brushes.Transparent, Children = { sheet } };
        var clock = Stopwatch.StartNew();
        var flow = new Flow(view, scroll, () => view.IsMouseOver ? Mouse.GetPosition(view) : new Point(view.ActualWidth * (0.5 + 0.3 * Math.Sin(clock.Elapsed.TotalSeconds * 0.9)), H / 2 + Room));
        for (var i = 0; i < Count; i++)
        {
            var hue = i * 137.5 % 360;
            var card = new Border
            {
                Width = W, Height = H, CornerRadius = new CornerRadius(9),
                Background = Ui.Frozen(new LinearGradientBrush(ColorField.Of(hue, 0.5, 0.86), ColorField.Of((hue + 40) % 360, 0.68, 0.3), 65)),
            };
            Canvas.SetLeft(card, Room + i * (W + Gap));
            Canvas.SetTop(card, Room);
            sheet.Children.Add(card);
            flow.Add(card);
        }
        (CornerRadius, Child) = (new CornerRadius(18), view);
        this.Paint(BackgroundProperty, "GlassFill");
        AutomationHidden();
        var turn = 1;
        var beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1700) };
        beat.Tick += (_, _) =>
        {
            if (view.IsMouseOver) return;
            if (flow.At < 5) turn = 1; else if (flow.At > (Count - 6) * (W + Gap) * 0.7) turn = -1;
            flow.Push(turn * 4);
        };
        view.SizeChanged += (_, _) => { flow.Lay(true, new Size(W, H), W + Gap, 2 * Room + Count * (W + Gap) - Gap - view.ActualWidth); flow.Wake(); };
        view.MouseMove += (_, _) => flow.Wake();
        view.MouseLeave += (_, _) => flow.Wake();
        PreviewMouseWheel += (_, e) => { e.Handled = true; flow.Push(-e.Delta / 120.0); };
        Loaded += (_, _) => { beat.Start(); flow.Wake(); };
        Unloaded += (_, _) => { beat.Stop(); flow.Clear(); };
    }

    // It is a picture of the effect, explained by the words beside it.
    private void AutomationHidden() => System.Windows.Automation.AutomationProperties.SetIsOffscreenBehavior(this, System.Windows.Automation.IsOffscreenBehavior.Offscreen);
}
