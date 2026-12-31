using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A field of one hue, from white to black, and the band of hues under it.</summary>
public sealed class ColorField : StackPanel
{
    private const double Tall = 150, Band = 18, Dot = 18;
    private readonly GradientStop _pure = new(Colors.Red, 1);
    private readonly Canvas _field = new() { Height = Tall, Background = Brushes.Transparent, Cursor = Cursors.Cross };
    private readonly Canvas _band = new() { Height = Band, Background = Brushes.Transparent, Cursor = Cursors.SizeWE };
    private readonly Ellipse _at = Mark(), _hueAt = Mark();
    private readonly Action<Color> _changed;
    private double _hue, _vivid, _bright;

    /// <param name="changed">Many times while dragging.</param>
    /// <param name="settled">Once, when the button is released.</param>
    public ColorField(Color start, Action<Color> changed, Action settled)
    {
        _changed = changed;
        AutomationProperties.SetName(this, L.T("Paleta"));
        var rainbow = new LinearGradientBrush { EndPoint = new Point(1, 0) };
        for (var i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(Of(i * 60 % 360, 1, 1), i / 6.0));
        var field = new Grid
        {
            Height = Tall,
            Children =
            {
                new Border { CornerRadius = new CornerRadius(14), Background = new LinearGradientBrush { EndPoint = new Point(1, 0), GradientStops = { new GradientStop(Colors.White, 0), _pure } } },
                new Border { CornerRadius = new CornerRadius(14), Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) },
                _field,
            },
        };
        var band = new Grid { Height = Band, Margin = new Thickness(0, 10, 0, 0), Children = { new Border { CornerRadius = new CornerRadius(Band / 2), Background = rainbow }, _band } };
        _field.Children.Add(_at);
        _band.Children.Add(_hueAt);
        Children.Add(field);
        Children.Add(band);
        Follow(_field, p => (_vivid, _bright) = (p.X, 1 - p.Y));
        Follow(_band, p => _hue = Math.Min(p.X * 360, 359.9));
        SizeChanged += (_, _) => Show();
        Set(start);

        void Follow(Canvas area, Action<Point> take)
        {
            void Take(MouseEventArgs e)
            {
                var p = e.GetPosition(area);
                take(new Point(Math.Clamp(p.X / Math.Max(1, area.ActualWidth), 0, 1), Math.Clamp(p.Y / Math.Max(1, area.ActualHeight), 0, 1)));
                Show();
                _changed(Of(_hue, _vivid, _bright));
            }
            area.MouseLeftButtonDown += (_, e) => { e.Handled = true; area.CaptureMouse(); Take(e); };
            area.MouseMove += (_, e) => { if (area.IsMouseCaptured) Take(e); };
            area.MouseLeftButtonUp += (_, _) => area.ReleaseMouseCapture();
            area.LostMouseCapture += (_, _) => settled();
        }
    }

    public void Set(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), span = max - Math.Min(r, Math.Min(g, b));
        // A grey has no hue: the one in view stays.
        if (span > 0) _hue = 60 * (max == r ? ((g - b) / span + 6) % 6 : max == g ? (b - r) / span + 2 : (r - g) / span + 4);
        (_vivid, _bright) = (max == 0 ? 0 : span / max, max);
        Show();
    }

    private void Show()
    {
        _pure.Color = Of(_hue, 1, 1);
        Canvas.SetLeft(_at, _vivid * _field.ActualWidth - Dot / 2);
        Canvas.SetTop(_at, (1 - _bright) * Tall - Dot / 2);
        Canvas.SetLeft(_hueAt, Math.Clamp(_hue / 360 * _band.ActualWidth - Dot / 2, 0, Math.Max(0, _band.ActualWidth - Dot)));
        Canvas.SetTop(_hueAt, (Band - Dot) / 2);
        _at.Fill = Ui.Brush(Of(_hue, _vivid, _bright));
        _hueAt.Fill = Ui.Brush(_pure.Color);
    }

    private static Ellipse Mark() => new()
    {
        Width = Dot, Height = Dot, Stroke = Brushes.White, StrokeThickness = 2.5, IsHitTestVisible = false,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 5, ShadowDepth = 0, Opacity = 0.6 },
    };

    public static Color Of(double hue, double vivid, double bright)
    {
        byte Part(double n)
        {
            var k = (n + hue / 60) % 6;
            return (byte)Math.Round(255 * (bright - bright * vivid * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1))));
        }
        return Color.FromRgb(Part(5), Part(3), Part(1));
    }
}

/// <summary>Covers the screen with a pane nobody sees, to take the colour of whatever is under the pointer.</summary>
public sealed class Dropper : Window
{
    private readonly Border _drop = new() { Width = 26, Height = 26, CornerRadius = new CornerRadius(13), BorderBrush = Brushes.White, BorderThickness = new Thickness(2) };
    private readonly TextBlock _code = Widgets.Label("", 14, Brushes.White);
    private Color? _found;

    private Dropper(Action<Color?> done)
    {
        (WindowStyle, AllowsTransparency, ResizeMode, ShowInTaskbar, Topmost, Cursor, Title) = (WindowStyle.None, true, ResizeMode.NoResize, false, true, Cursors.Cross, L.T("Tomar un color de la pantalla"));
        // The least that still catches the click.
        Background = Ui.Brush(Color.FromArgb(1, 0, 0, 0));
        (Left, Top, Width, Height) = (SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        _code.Margin = new Thickness(9, 0, 5, 0);
        var card = new Border
        {
            CornerRadius = new CornerRadius(20), Padding = new Thickness(7), Background = Ui.Brush(Color.FromArgb(0xEE, 0x12, 0x14, 0x19)), IsHitTestVisible = false, Visibility = Visibility.Hidden,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _drop, _code } },
        };
        Content = new Canvas { Children = { card } };
        MouseMove += (_, e) =>
        {
            var c = Native.ColorAtCursor();
            _drop.Background = Ui.Brush(c);
            _code.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            // Away from the pointer, so that it never takes its own colour, and to the other side near the end of the screen.
            var p = e.GetPosition(this);
            Canvas.SetLeft(card, p.X > ActualWidth - 170 ? p.X - 150 : p.X + 22);
            Canvas.SetTop(card, p.Y > ActualHeight - 90 ? p.Y - 62 : p.Y + 22);
            card.Visibility = Visibility.Visible;
        };
        MouseLeftButtonDown += (_, _) => { _found = Native.ColorAtCursor(); Close(); };
        MouseRightButtonDown += (_, _) => Close();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Closed += (_, _) => done(_found);
    }

    /// <summary>Null when the user changed their mind.</summary>
    public static void Pick(Action<Color?> done)
    {
        var window = new Dropper(done);
        window.Show();
        window.Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(window).Handle);
    }
}
