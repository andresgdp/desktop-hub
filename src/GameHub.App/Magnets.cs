using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// The places that attract a bar while it is dragged, shown with a thin line of light. Along a side of the screen it
/// rises towards the bar like a low hill, more the nearer it is, and glows once the bar is in its place.
/// </summary>
public sealed class Magnets
{
    /// <summary>How near a place attracts the bar, and from how far away its hill begins to rise.</summary>
    public const double Reach = 16, Far = 130;
    private const double Tall = 18;
    private readonly Hill[] _hills;
    private readonly Thread[] _threads;

    /// <param name="glow">The light of the wallpaper, which tinges the lines.</param>
    public Magnets(Color glow)
    {
        var light = Images.Mix(Colors.White, glow, 0.3);
        _hills = [.. Enum.GetValues<DockEdge>().Select(e => new Hill(e, light))];
        _threads = [new Thread(upright: true, light), new Thread(upright: false, light)];
    }

    /// <param name="bar">Where the bar is; null once it was let go.</param>
    /// <param name="area">Of the monitor it is over.</param>
    /// <param name="dpi">Pixels in a unit of all these.</param>
    public void Follow(Rect? bar, Rect area, double dpi, double gap, double step)
    {
        foreach (var hill in _hills)
        {
            double rise = 0, along = double.NaN;
            var held = false;
            if (bar is { } b)
            {
                var (away, middle, length) = hill.Edge switch
                {
                    DockEdge.Left => (b.Left - area.Left, b.Top + b.Height / 2, b.Height), DockEdge.Right => (area.Right - b.Right, b.Top + b.Height / 2, b.Height),
                    DockEdge.Top => (b.Top - area.Top, b.Left + b.Width / 2, b.Width), _ => (area.Bottom - b.Bottom, b.Left + b.Width / 2, b.Width),
                };
                var near = Math.Clamp(1 - (away - gap) / Far, 0, 1);
                // It reaches out to the bar but never touches it.
                rise = near * near * (3 - 2 * near) * Math.Max(4, Math.Min(Tall, away - 7));
                held = Math.Abs(away - gap) < 1;
                along = middle;
            }
            hill.Follow(rise, along, held, area, dpi, step);
        }
        for (var i = 0; i < 2; i++)
        {
            double off = double.PositiveInfinity;
            if (bar is { } b) off = Math.Abs(i == 0 ? b.Left + b.Width / 2 - area.Left - area.Width / 2 : b.Top + b.Height / 2 - area.Top - area.Height / 2);
            _threads[i].Follow(off < 1 ? 1 : off < 60 ? 0.4 * (1 - off / 60) : 0, area, dpi, step);
        }
    }

    public bool Still => _hills.All(h => h.Still) && _threads.All(t => t.Still);

    public void Close()
    {
        foreach (var hill in _hills) hill.Close();
        foreach (var thread in _threads) thread.Close();
    }

    /// <summary>A window that is only looked at: it takes neither clicks nor the focus.</summary>
    /// <param name="touchable">It does take clicks, but still not the focus.</param>
    internal static void Ghost(Window window, bool touchable = false)
    {
        (window.WindowStyle, window.AllowsTransparency, window.Background, window.ResizeMode, window.ShowInTaskbar, window.ShowActivated, window.IsHitTestVisible, window.Topmost) = (WindowStyle.None, true, null, ResizeMode.NoResize, false, false, touchable, true);
        window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            Native.SetWindowLongPtr(handle, Native.GWL_EXSTYLE, Native.GetWindowLongPtr(handle, Native.GWL_EXSTYLE) | (nint)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | (touchable ? 0 : Native.WS_EX_TRANSPARENT)));
        };
    }

    /// <summary>A line of light, crisp over its own glow.</summary>
    private static Grid Light(FrameworkElement line, FrameworkElement glow, double soft)
    {
        glow.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = soft, KernelType = System.Windows.Media.Effects.KernelType.Gaussian, RenderingBias = System.Windows.Media.Effects.RenderingBias.Performance };
        return new Grid { Children = { glow, line } };
    }

    private static Color Clear(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    /// <summary>The line along one side of the screen, which rises like a low hill towards the bar.</summary>
    private sealed class Hill
    {
        private const double Long = 560, Deep = 72, Wide = 82, Inset = 1.5;
        private const int Points = 56;
        public readonly DockEdge Edge;
        private readonly Path _line, _glow, _haze;
        private readonly LinearGradientBrush _fade;
        private Window? _window;
        private double _rise, _speed, _goal, _bright, _along = double.NaN;

        public Hill(DockEdge edge, Color light)
        {
            Edge = edge;
            var end = Side ? new Point(0, 1) : new Point(1, 0);
            Brush Along(byte alpha) => Ui.Frozen(new LinearGradientBrush([new(Clear(light, 0), 0.04), new(Clear(light, alpha), 0.5), new(Clear(light, 0), 0.96)], new Point(0, 0), end));
            _line = new Path { Stroke = Along(0xF2), StrokeThickness = 1.4, StrokeLineJoin = PenLineJoin.Round };
            _glow = new Path { Stroke = Along(0xB0), StrokeThickness = 5, StrokeLineJoin = PenLineJoin.Round };
            // What is under the line takes a breath of its light.
            _fade = new LinearGradientBrush(Clear(light, 0x30), Clear(light, 0), 0) { MappingMode = BrushMappingMode.Absolute };
            _haze = new Path { Fill = _fade };
        }

        public bool Still => _goal == 0 && _rise < 0.4 && _bright < 0.02;
        private bool Side => Edge is DockEdge.Left or DockEdge.Right;

        /// <param name="held">The bar is already in its place at this side.</param>
        public void Follow(double goal, double along, bool held, Rect area, double dpi, double step)
        {
            _goal = goal;
            if (!double.IsNaN(along)) _along = along;
            for (var i = 0; i < 2; i++)
            {
                // Soft enough to swing past its height once.
                _speed += ((goal - _rise) * 260 - _speed * 17) * step / 2;
                _rise += _speed * step / 2;
            }
            _bright += ((goal == 0 ? 0 : held ? 1 : 0.18 + 0.4 * goal / Tall) - _bright) * Math.Min(1, step * 12);
            if (double.IsNaN(_along) || Still) { if (_window is not null) _window.Opacity = 0; return; }
            double w = Side ? Deep : Long, h = Side ? Long : Deep;
            double left = Edge switch { DockEdge.Left => area.Left, DockEdge.Right => area.Right - w, _ => _along - w / 2 }, top = Edge switch { DockEdge.Top => area.Top, DockEdge.Bottom => area.Bottom - h, _ => _along - h / 2 };
            if (_window is null)
            {
                var light = Light(_line, _glow, 20);
                light.Children.Insert(0, _haze);
                _window = new Window { Content = light, Width = w, Height = h, Left = left, Top = top, Title = "Desklean" };
                Ghost(_window);
                _window.Show();
            }
            Native.SetWindowPos(new WindowInteropHelper(_window).Handle, 0, (int)Math.Round(left * dpi), (int)Math.Round(top * dpi), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            var peak = Math.Max(0, _rise);
            _line.Data = _glow.Data = Trace(peak, closed: false);
            _haze.Data = Trace(peak, closed: true);
            (_fade.StartPoint, _fade.EndPoint) = (At(0, peak), At(0, 0));
            _window.Opacity = Math.Clamp(_bright, 0, 1);
        }

        /// <summary>A point of the window: how far from the middle of the line, and from the side of the screen.</summary>
        private Point At(double along, double away) => Edge switch
        {
            DockEdge.Bottom => new(Long / 2 + along, Deep - Inset - away), DockEdge.Top => new(Long / 2 + along, Inset + away),
            DockEdge.Left => new(Inset + away, Long / 2 + along), _ => new(Deep - Inset - away, Long / 2 + along),
        };

        private StreamGeometry Trace(double peak, bool closed)
        {
            var shape = new StreamGeometry();
            using (var pen = shape.Open())
            {
                pen.BeginFigure(At(-Long / 2, 0), closed, closed);
                pen.PolyLineTo([.. Enumerable.Range(1, Points).Select(i => { var x = Long * ((double)i / Points - 0.5); return At(x, peak * Math.Exp(-x * x / (Wide * Wide))); })], true, true);
            }
            shape.Freeze();
            return shape;
        }

        public void Close() => _window?.Close();
    }

    /// <summary>Marks the middle of the screen.</summary>
    private sealed class Thread(bool upright, Color light)
    {
        private const double Thick = 31;
        private Window? _window;
        private double _now, _goal;
        private Rect _area;
        public bool Still => _goal == 0 && _now < 0.02;

        public void Follow(double goal, Rect area, double dpi, double step)
        {
            _goal = goal;
            _now += (goal - _now) * Math.Min(1, step * 14);
            if (_window is not null && _area != area) { _window.Close(); _window = null; }
            if (_window is null)
            {
                if (goal == 0) return;
                _area = area;
                Border Line(double thick, byte alpha) => new()
                {
                    Background = Ui.Frozen(new LinearGradientBrush([new(Clear(light, 0), 0.05), new(Clear(light, alpha), 0.35), new(Clear(light, alpha), 0.65), new(Clear(light, 0), 0.95)], new Point(0, 0), upright ? new Point(0, 1) : new Point(1, 0))),
                    Width = upright ? thick : double.NaN, Height = upright ? double.NaN : thick,
                };
                _window = new Window
                {
                    Content = Light(Line(1, 0xD8), Line(3, 0x90), 16), Title = "Desklean", Opacity = 0,
                    Width = upright ? Thick : area.Width, Height = upright ? area.Height : Thick,
                    Left = upright ? area.Left + Math.Floor((area.Width - Thick) / 2) : area.Left, Top = upright ? area.Top : area.Top + Math.Floor((area.Height - Thick) / 2),
                };
                (_window.MinWidth, _window.MinHeight) = (0, 0);
                Ghost(_window);
                _window.Show();
                Native.SetWindowPos(new WindowInteropHelper(_window).Handle, 0, (int)Math.Round(_window.Left * dpi), (int)Math.Round(_window.Top * dpi), (int)Math.Round(_window.Width * dpi), (int)Math.Round(_window.Height * dpi), Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
            _window.Opacity = _now;
        }

        public void Close() => _window?.Close();
    }
}

/// <summary>A tag that goes with the pointer while something is dragged, and says what would happen if it were let go.</summary>
public sealed class DragTag
{
    private readonly Window _window = new() { SizeToContent = SizeToContent.WidthAndHeight, Title = "Desklean" };
    private readonly TextBlock _title = Widgets.Label("", 15, Brushes.White), _text = Widgets.Label("", 13, Ui.Brush(Color.FromArgb(0xD0, 255, 255, 255)));

    public DragTag(string? glyph, string title)
    {
        Magnets.Ghost(_window);
        (_title.Text, _title.FontWeight, _title.HorizontalAlignment, _text.HorizontalAlignment) = (title, FontWeights.Medium, HorizontalAlignment.Left, HorizontalAlignment.Left);
        _title.Visibility = title.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph is not null) { var drawing = Widgets.Glyph(glyph, Brushes.White, 22, 1.5); drawing.Margin = new Thickness(0, 0, 11, 0); row.Children.Add(drawing); }
        row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _title, _text } });
        _window.Content = new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(16, 9, 18, 10), Background = Ui.Brush(Color.FromArgb(0xEA, 0x14, 0x16, 0x1C)), BorderBrush = Ui.Brush(Color.FromArgb(0x50, 255, 255, 255)), BorderThickness = new Thickness(1), Child = row };
        _window.Speaking();
    }

    public void Say(string text)
    {
        (_text.Text, _text.Visibility) = (text, text.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
        if (!_window.IsVisible) _window.Show();
        Follow();
    }

    public void Follow()
    {
        if (!_window.IsVisible) return;
        var p = Native.Cursor();
        var dpi = VisualTreeHelper.GetDpi(_window).DpiScaleX;
        var screen = Displays.At(p).Bounds;
        double x = Math.Min(p.X + 20 * dpi, screen.X + screen.Width - _window.ActualWidth * dpi), y = p.Y + 24 * dpi;
        if (y + _window.ActualHeight * dpi > screen.Y + screen.Height) y = p.Y - (_window.ActualHeight + 12) * dpi;
        Native.SetWindowPos(new WindowInteropHelper(_window).Handle, 0, (int)x, (int)y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    public void Close() => _window.Close();
}
