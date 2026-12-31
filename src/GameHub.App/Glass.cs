using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A rounded shape: centre, half size and radius, in the coordinates of its window.</summary>
public readonly record struct Blob(double X, double Y, double W, double H, double R)
{
    public Rect Bounds => new(X - W, Y - H, 2 * W, 2 * H);
    public static Blob From(Rect r, double radius) => new(r.X + r.Width / 2, r.Y + r.Height / 2, r.Width / 2, r.Height / 2, radius);
}

internal sealed class GlassEffect : ShaderEffect
{
    private static readonly PixelShader Code = Load();
    public static readonly DependencyProperty WallProperty = RegisterPixelShaderSamplerProperty("Wall", typeof(GlassEffect), 0);
    public static readonly DependencyProperty SpaceProperty = Constant("Space", 0), AProperty = Constant("A", 1), BProperty = Constant("B", 2),
        LookProperty = Constant("Look", 3), LightProperty = Constant("Light", 4), LightColorProperty = Constant("LightColor", 5), TintProperty = Constant("Tint", 6),
        MatterProperty = Constant("Matter", 7), PointerProperty = Constant("Pointer", 8);

    public GlassEffect()
    {
        PixelShader = Code;
        foreach (var p in new[] { WallProperty, SpaceProperty, AProperty, BProperty, LookProperty, LightProperty, LightColorProperty, TintProperty, MatterProperty, PointerProperty })
            UpdateShaderValue(p);
    }

    private static PixelShader Load()
    {
        var shader = new PixelShader { UriSource = new Uri("pack://application:,,,/Desklean;component/Glass.ps") };
        shader.Freeze();
        return shader;
    }

    private static DependencyProperty Constant(string name, int register) => DependencyProperty.Register(
        name, typeof(Point4D), typeof(GlassEffect), new UIPropertyMetadata(default(Point4D), PixelShaderConstantCallback(register)));
}

/// <summary>
/// A pane of glass over the wallpaper. It bends a still crop of the desktop picture, takes its light and
/// tint from it, and draws only while its shape is moving.
/// </summary>
public sealed class Glass : FrameworkElement
{
    /// <summary>Extra wallpaper around the window, so that the bent edges have something to show.</summary>
    public const double Margin_ = 64;
    private readonly GlassEffect _effect = new();
    private readonly Rectangle _pane = new() { Fill = Brushes.Black };
    // Both shapes, the light that follows the pointer, the trust in the still, and how much of the live desktop shows.
    private const int Shapes = 10, Trust = 13, Live = 14, Values = 15;
    private readonly double[] _now = new double[Values], _speed = new double[Values], _goal = new double[Values];
    private double _flow;
    private readonly Stopwatch _clock = new();
    private double _last;
    private bool _moving, _placed, _dressed;

    public Glass()
    {
        IsHitTestVisible = false;
        _pane.Effect = _effect;
        // Without a still yet, the edge would be black.
        _now[Live] = _goal[Live] = 100;
        AddVisualChild(_pane);
    }

    public bool Animations { get; set; } = true;
    public event Action? Settled;

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _pane;
    protected override Size MeasureOverride(Size s) { _pane.Measure(s); return default; }
    protected override Size ArrangeOverride(Size s) { _pane.Arrange(new Rect(s)); _size = s; Draw(); return s; }

    /// <summary>What lies behind has moved on; everything else stays.</summary>
    public void Follow(BitmapSource wall)
    {
        var brush = new ImageBrush(wall) { Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.Linear);
        brush.Freeze();
        _effect.SetValue(GlassEffect.WallProperty, brush);
    }

    public void Dress(BitmapSource? wall, Point light, Color lightColor, Color tint, GlassConfig look)
    {
        if (wall is not null)
        {
            var brush = new ImageBrush(wall) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.Linear);
            brush.Freeze();
            _effect.SetValue(GlassEffect.WallProperty, brush);
            if (!_dressed) (_dressed, _now[Trust], _goal[Trust]) = (true, 100, 100);
        }
        _refraction = look.Refraction;
        _rim = look.Rim / 100;
        _motion = look.Motion;
        _clear = Math.Clamp(1 - (look.Blur - 1) / 5, 0, 1);
        _matter = new Point4D(look.Bright / 100 * 0.4, look.Prism / 100, look.Shadow / 100 * 0.7, 0);
        _light = new Point4D(light.X, light.Y, look.Tint / 100, 0);
        _effect.SetValue(GlassEffect.LightColorProperty, Vector(lightColor));
        _effect.SetValue(GlassEffect.TintProperty, Vector(tint));
        Draw();
    }

    private GlassMotion _motion;
    private double _refraction, _rim, _clear;
    private Point4D _matter, _light;
    private Size _size;
    private static Point4D Vector(Color c) => new(c.R / 255.0, c.G / 255.0, c.B / 255.0, 1);

    public void Move(Blob a, Blob b, bool animate)
    {
        double[] goal = [a.X, a.Y, a.W, a.H, a.R, b.X, b.Y, b.W, b.H, b.R];
        goal.CopyTo(_goal, 0);
        if (!animate || !Animations || !_placed)
        {
            _placed = true;
            goal.CopyTo(_now, 0);
            Array.Clear(_speed);
            _flow = 0;
            Stop();
            Draw();
            Settled?.Invoke();
            return;
        }
        Run();
    }

    /// <summary>The glint under the pointer. It trails behind a little, like light inside a drop.</summary>
    public void Shine(Point? at)
    {
        if (!Animations) return;
        if (at is { } p)
        {
            // Coming from outside, it starts where the pointer is.
            if (_goal[12] == 0 && _now[12] < 5) (_now[10], _now[11]) = (p.X, p.Y);
            (_goal[10], _goal[11], _goal[12]) = (p.X, p.Y, 100);
        }
        else if (_goal[12] == 0) return;
        else _goal[12] = 0;
        Run();
    }

    /// <summary>
    /// The still no longer looks like the wallpaper: it is hidden at once and the whole pane shows the live desktop.
    /// When it can be trusted again, the bent edge comes back softly.
    /// </summary>
    public void Believe(bool still)
    {
        if (_goal[Trust] == (still ? 100 : 0)) return;
        _goal[Trust] = still ? 100 : 0;
        if (!still || !Animations) (_now[Trust], _speed[Trust]) = (_goal[Trust], 0);
        if (still && Animations) Run(); else Draw();
    }

    /// <summary>Whether the middle of a clear pane shows the screen itself, or the picture that the glass has.</summary>
    /// <param name="softly">Both show the same thing, one of them blurred.</param>
    public void SeeThrough(bool yes, bool softly)
    {
        if (_goal[Live] == (yes ? 100 : 0)) return;
        _goal[Live] = yes ? 100 : 0;
        if (softly && Animations) { Run(); return; }
        _now[Live] = _goal[Live];
        _speed[Live] = 0;
        Draw();
    }

    /// <summary>Stiffness and damping of one value. Position and size of one axis share them, or the fixed edge would shake.</summary>
    private (double K, double C) Spring(int i)
    {
        if (i >= Shapes) return (150, 24);
        var (k, c) = _motion switch { GlassMotion.Calm => (190.0, 27.5), GlassMotion.Elastic => (270.0, 17.0), _ => (235.0, 21.5) };
        var part = i % 5;
        // It spreads sideways first and fills upwards after; the second half is pulled along by the first.
        var haste = part is 0 or 2 ? 1.25 : part is 1 or 3 ? 0.9 : 1;
        if (i >= 5) haste *= 0.78;
        return (k * haste, c * Math.Sqrt(haste));
    }

    private void Run()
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

    private void Frame(object? sender, EventArgs e)
    {
        var time = _clock.Elapsed.TotalSeconds;
        var step = Math.Min(0.032, time - _last);
        if (step <= 0) return;
        _last = time;
        var busy = false;
        double speed = 0;
        for (var i = 0; i < _now.Length; i++)
        {
            var (k, c) = Spring(i);
            for (var half = 0; half < 2; half++)
            {
                _speed[i] += ((_goal[i] - _now[i]) * k - _speed[i] * c) * step / 2;
                _now[i] += _speed[i] * step / 2;
            }
            if (Math.Abs(_goal[i] - _now[i]) > 0.08 || Math.Abs(_speed[i]) > 0.5) busy = true;
            else (_now[i], _speed[i]) = (_goal[i], 0);
            if (i < Shapes) speed = Math.Max(speed, Math.Abs(_speed[i]));
        }
        // While it moves, the join between both halves is thicker, and it thins until it breaks.
        _flow += (Math.Min(1, speed / 700) - _flow) * Math.Min(1, step * 14);
        if (!busy) _flow = 0;
        Draw();
        if (busy) return;
        Stop();
        Settled?.Invoke();
    }

    private void Draw()
    {
        _effect.SetValue(GlassEffect.SpaceProperty, new Point4D(Math.Max(1, _size.Width), Math.Max(1, _size.Height), Margin_, 22 + (_motion == GlassMotion.Calm ? 15 : 46) * _flow));
        _effect.SetValue(GlassEffect.AProperty, new Point4D(_now[0], _now[1], Math.Max(0, _now[2]), Math.Max(0, _now[3])));
        _effect.SetValue(GlassEffect.BProperty, new Point4D(_now[5], _now[6], Math.Max(0, _now[7]), Math.Max(0, _now[8])));
        _effect.SetValue(GlassEffect.LookProperty, new Point4D(Math.Max(0, _now[4]), Math.Max(0, _now[9]), _refraction, _rim));
        var trust = Math.Clamp(_now[Trust] / 100, 0, 1);
        _effect.SetValue(GlassEffect.MatterProperty, new Point4D(_matter.X, _matter.Y, _matter.Z, trust));
        _effect.SetValue(GlassEffect.LightProperty, new Point4D(_light.X, _light.Y, _light.Z, _clear * Math.Clamp(_now[Live] / 100, 0, 1)));
        _effect.SetValue(GlassEffect.PointerProperty, new Point4D(_now[10], _now[11], Math.Max(0, _now[12]) / 100, 0));
    }
}
