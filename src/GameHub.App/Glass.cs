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
        LookProperty = Constant("Look", 3), LightProperty = Constant("Light", 4), LightColorProperty = Constant("LightColor", 5), TintProperty = Constant("Tint", 6);

    public GlassEffect()
    {
        PixelShader = Code;
        foreach (var p in new[] { WallProperty, SpaceProperty, AProperty, BProperty, LookProperty, LightProperty, LightColorProperty, TintProperty })
            UpdateShaderValue(p);
    }

    private static PixelShader Load()
    {
        var shader = new PixelShader { UriSource = new Uri("pack://application:,,,/DesktopGameHub;component/Glass.ps") };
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
    private readonly double[] _now = new double[10], _speed = new double[10], _goal = new double[10];
    private readonly Stopwatch _clock = new();
    private double _last;
    private bool _moving, _placed;

    public Glass()
    {
        IsHitTestVisible = false;
        _pane.Effect = _effect;
        AddVisualChild(_pane);
    }

    public bool Animations { get; set; } = true;
    public event Action? Settled;

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _pane;
    protected override Size MeasureOverride(Size s) { _pane.Measure(s); return default; }
    protected override Size ArrangeOverride(Size s) { _pane.Arrange(new Rect(s)); _size = s; Draw(); return s; }

    public void Dress(BitmapSource? wall, Point light, Color lightColor, Color tint, GlassConfig look)
    {
        if (wall is not null)
        {
            var brush = new ImageBrush(wall) { Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.Linear);
            brush.Freeze();
            _effect.SetValue(GlassEffect.WallProperty, brush);
        }
        _refraction = look.Refraction;
        _rim = look.Rim / 100;
        _effect.SetValue(GlassEffect.LightProperty, new Point4D(light.X, light.Y, look.Tint / 100, 0));
        _effect.SetValue(GlassEffect.LightColorProperty, Vector(lightColor));
        _effect.SetValue(GlassEffect.TintProperty, Vector(tint));
        Draw();
    }

    private double _refraction, _rim;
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
            Stop();
            Draw();
            Settled?.Invoke();
            return;
        }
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
        for (var i = 0; i < _now.Length; i++)
        {
            for (var half = 0; half < 2; half++)
            {
                _speed[i] += ((_goal[i] - _now[i]) * 260 - _speed[i] * 26) * step / 2;
                _now[i] += _speed[i] * step / 2;
            }
            if (Math.Abs(_goal[i] - _now[i]) > 0.08 || Math.Abs(_speed[i]) > 0.5) busy = true;
            else (_now[i], _speed[i]) = (_goal[i], 0);
        }
        Draw();
        if (busy) return;
        Stop();
        Settled?.Invoke();
    }

    private void Draw()
    {
        _effect.SetValue(GlassEffect.SpaceProperty, new Point4D(Math.Max(1, _size.Width), Math.Max(1, _size.Height), Margin_, 25));
        _effect.SetValue(GlassEffect.AProperty, new Point4D(_now[0], _now[1], Math.Max(0, _now[2]), Math.Max(0, _now[3])));
        _effect.SetValue(GlassEffect.BProperty, new Point4D(_now[5], _now[6], Math.Max(0, _now[7]), Math.Max(0, _now[8])));
        _effect.SetValue(GlassEffect.LookProperty, new Point4D(Math.Max(0, _now[4]), Math.Max(0, _now[9]), _refraction, _rim));
    }
}
