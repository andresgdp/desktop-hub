using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// The signature of the author, engraved in the glass by a beam of light the first time it is seen. It is cut in fine
/// lines, as a laser does, with a glint on the lower edge of each cut. Going over it, the light goes by again.
/// </summary>
public sealed class Engraving : FrameworkElement
{
    private const string Author = "andresgdp", Page = "https://github.com/andresgdp", Project = "https://github.com/andresgdp/desktop-hub";

    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(nameof(Ink), typeof(Brush), typeof(Engraving), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty GlintProperty = DependencyProperty.Register(nameof(Glint), typeof(Brush), typeof(Engraving), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>How far the engraving has got, from 0 to 1.</summary>
    public static readonly DependencyProperty CutProperty = DependencyProperty.Register(nameof(Cut), typeof(double), typeof(Engraving), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Where the light is, from 0 to 1. At the ends it cannot be seen.</summary>
    public static readonly DependencyProperty BeamProperty = DependencyProperty.Register(nameof(Beam), typeof(double), typeof(Engraving), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly bool _animated;
    private ScrollViewer? _scroller;

    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }
    public Brush Glint { get => (Brush)GetValue(GlintProperty); set => SetValue(GlintProperty, value); }
    public double Cut { get => (double)GetValue(CutProperty); set => SetValue(CutProperty, value); }
    public double Beam { get => (double)GetValue(BeamProperty); set => SetValue(BeamProperty, value); }

    private Engraving(bool animated)
    {
        (_animated, Height, MinWidth) = (animated, 92, 260);
        this.Paint(InkProperty, "GlassInk").Paint(GlintProperty, "GlassOnInk");
        if (!animated) return;
        Cut = 0;
        Loaded += (_, _) =>
        {
            for (DependencyObject? up = this; up is not null && _scroller is null; up = VisualTreeHelper.GetParent(up)) _scroller = up as ScrollViewer;
            if (_scroller is null) Engrave(); else { _scroller.ScrollChanged += Look; Look(null, null); }
        };
        Unloaded += (_, _) => { if (_scroller is not null) _scroller.ScrollChanged -= Look; };
        MouseEnter += (_, _) => { if (Cut >= 1) Sweep(BeamProperty, 900); };
    }

    /// <summary>The signature as a link to the author.</summary>
    public static Button Signature(Hub hub)
    {
        var button = Ui.Press(new Engraving(hub.Settings.Animations), L.F($"Hecho por {Author}, en GitHub"), () => Open(Page), "TileButton");
        (button.HorizontalAlignment, button.HorizontalContentAlignment, button.Margin) = (HorizontalAlignment.Stretch, HorizontalAlignment.Stretch, new Thickness(0, 26, 0, 0));
        return button;
    }

    public static void OpenProject() => Open(Project);

    private static void Open(string page)
    {
        try { using var _ = Process.Start(new ProcessStartInfo(page) { UseShellExecute = true }); }
        catch (Win32Exception) { } // There is no browser.
    }

    private void Look(object? sender, ScrollChangedEventArgs? e)
    {
        if (_scroller is null || TranslatePoint(new Point(0, Height * 0.6), _scroller).Y > _scroller.ViewportHeight) return;
        _scroller.ScrollChanged -= Look;
        Engrave();
    }

    private void Engrave()
    {
        Sweep(CutProperty, 1300);
        Sweep(BeamProperty, 1300);
    }

    private void Sweep(DependencyProperty what, int milliseconds) =>
        BeginAnimation(what, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }, BeginTime = TimeSpan.FromMilliseconds(what == CutProperty || Cut < 1 ? 150 : 0) });

    protected override void OnRender(DrawingContext d)
    {
        double wide = ActualWidth, middle = wide / 2;
        // So that the whole of it answers to the pointer.
        d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var small = Text(string.Join(" ", L.T("Hecho por").ToUpper(L.Culture).ToCharArray()), Widgets.Sans, 9.5, FontWeights.Medium);
        var name = Text(Author, Widgets.Serif, 42, FontWeights.Normal);
        var place = Text("github.com/" + Author, Widgets.Dots, 13.5, FontWeights.Bold);

        d.PushClip(new RectangleGeometry(new Rect(0, 0, Math.Max(0, wide * Cut), ActualHeight)));
        d.PushOpacity(0.72);
        d.DrawText(small, new Point(middle - small.Width / 2, 0));
        d.DrawText(place, new Point(middle - place.Width / 2, 70));
        d.Pop();

        var cut = name.BuildGeometry(new Point(middle - name.Width / 2, 14));
        // The light rests on the lower edge of what is cut.
        d.PushTransform(new TranslateTransform(0, 0.9));
        d.PushOpacity(0.4);
        d.DrawGeometry(null, new Pen(Glint, 0.9), cut);
        d.Pop();
        d.Pop();
        d.PushOpacity(0.22);
        d.DrawGeometry(Ink, null, cut);
        d.Pop();
        d.PushClip(cut);
        var line = new Pen(Ink, 0.75);
        for (var y = cut.Bounds.Top; y < cut.Bounds.Bottom; y += 1.75) d.DrawLine(line, new Point(cut.Bounds.Left, y), new Point(cut.Bounds.Right, y));
        d.Pop();
        d.DrawGeometry(null, new Pen(Ink, 0.7), cut);
        d.Pop();

        if (Beam is <= 0 or >= 1) return;
        // The beam, brighter where it touches the glass.
        var x = wide * Beam;
        var strength = Math.Min(1, 6 * Math.Min(Beam, 1 - Beam));
        d.PushOpacity(strength);
        d.PushOpacityMask(new LinearGradientBrush([new(Colors.Transparent, 0), new(Colors.White, 0.45), new(Colors.White, 0.6), new(Colors.Transparent, 1)], 90));
        d.DrawRectangle(Ink, null, new Rect(x - 0.6, 4, 1.2, ActualHeight - 8));
        d.Pop();
        d.PushOpacityMask(new RadialGradientBrush(Color.FromArgb(150, 255, 255, 255), Colors.Transparent));
        d.DrawEllipse(Ink, null, new Point(x, 40), 15, 30);
        d.Pop();
        d.Pop();
    }

    private FormattedText Text(string text, FontFamily font, double size, FontWeight weight) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, weight, FontStretches.Normal), size, Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
