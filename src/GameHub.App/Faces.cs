using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using GameHub.Core;

namespace GameHub.App;

/// <summary>The clocks that are drawn, and not only written.</summary>
internal static class Faces
{
    private static readonly Brush Coral = Ui.Brush(Color.FromRgb(0xF0, 0x6A, 0x4A));

    /// <summary>Null for the styles that are plain digits.</summary>
    public static FrameworkElement? Make(ClockStyle style, DateTime t, string hour, string minute, Brush ink, Brush soft, double s, bool upright) => style switch
    {
        ClockStyle.Roman => Roman(t, ink, soft, 58 * s),
        ClockStyle.Numerals => Numerals(t, hour, ink, soft, s, upright),
        ClockStyle.Flip => Flip(hour, minute, ink, soft, s, upright),
        ClockStyle.Ring => Ring(t, $"{hour}:{minute}", ink, soft, s),
        ClockStyle.Orbit => Orbit(t, ink, soft, 48 * s),
        ClockStyle.Bauhaus => Bauhaus(t, ink, soft, 50 * s),
        ClockStyle.Outline => Outline(hour, minute, ink, s, upright),
        ClockStyle.Duo => Duo(hour, minute, ink, soft, s, upright),
        _ => null,
    };

    private static double HourTurn(DateTime t) => (t.Hour % 12 + t.Minute / 60.0) / 12;
    private static Point At(double c, double turn, double length) => new(c + length * Math.Sin(turn * 2 * Math.PI), c - length * Math.Cos(turn * 2 * Math.PI));

    private static Canvas Board(double size) => new() { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

    private static Path Stroke(Geometry shape, Brush ink, double width, double opacity = 1) => new()
    {
        Data = shape, Stroke = ink, StrokeThickness = width, Opacity = opacity, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
    };

    private static Path Fill(Geometry shape, Brush ink, double opacity = 1) => new() { Data = shape, Fill = ink, Opacity = opacity };
    private static LineGeometry Line(Point a, Point b) => new(a, b);

    private static void Put(Canvas board, string text, FontFamily font, double size, Brush ink, Point middle)
    {
        var words = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, ink, 1);
        var shape = words.BuildGeometry(default);
        var box = shape.Bounds;
        // By what is drawn and not by the line, so that every numeral is truly centred on its place.
        shape.Transform = new TranslateTransform(middle.X - box.X - box.Width / 2, middle.Y - box.Y - box.Height / 2);
        board.Children.Add(Fill(shape, ink));
    }

    private static Canvas Roman(DateTime t, Brush ink, Brush soft, double size)
    {
        var board = Board(size);
        var c = size / 2;
        board.Children.Add(Stroke(new EllipseGeometry(new Point(c, c), c - 1, c - 1), soft, 1, 0.55));
        string[] numbers = ["XII", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI"];
        for (var i = 0; i < 12; i++)
        {
            if (i % 3 == 0) Put(board, numbers[i], Widgets.Serif, size * 0.185, ink, At(c, i / 12.0, c * 0.76));
            else board.Children.Add(Stroke(Line(At(c, i / 12.0, c * 0.78), At(c, i / 12.0, c * 0.86)), soft, 1));
        }
        board.Children.Add(Stroke(Line(At(c, HourTurn(t) + 0.5, c * 0.1), At(c, HourTurn(t), c * 0.42)), ink, size / 26));
        board.Children.Add(Stroke(Line(At(c, t.Minute / 60.0 + 0.5, c * 0.12), At(c, t.Minute / 60.0, c * 0.66)), ink, size / 42));
        board.Children.Add(Fill(new EllipseGeometry(new Point(c, c), size / 26, size / 26), ink));
        return board;
    }

    private static FrameworkElement Numerals(DateTime t, string hour, Brush ink, Brush soft, double s, bool upright)
    {
        TextBlock Part(int number, Brush color, double size)
        {
            var words = Widgets.Label(number == 0 ? "—" : Moments.Roman(number), size, color);
            words.FontFamily = Widgets.Serif;
            return words;
        }
        var top = Part(int.Parse(hour, CultureInfo.InvariantCulture), ink, (upright ? 24 : 33) * s);
        var bottom = Part(t.Minute, soft, (upright ? 17 : 33) * s);
        if (upright) return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { top, bottom } };
        var dot = new Ellipse { Width = 3.5 * s, Height = 3.5 * s, Fill = soft, Margin = new Thickness(9 * s, 3 * s, 9 * s, 0), VerticalAlignment = VerticalAlignment.Center };
        // As wide as almost any minute needs, so that the bar does not breathe with every one.
        return new Grid { MinWidth = 128 * s, VerticalAlignment = VerticalAlignment.Center, Children = { new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { top, dot, bottom } } } };
    }

    private static StackPanel Flip(string hour, string minute, Brush ink, Brush soft, double s, bool upright)
    {
        var panel = new StackPanel { Orientation = upright ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var part in new[] { hour, minute })
        {
            var digits = Widgets.Label(part, 26 * s, ink);
            digits.FontWeight = FontWeights.SemiBold;
            System.Windows.Documents.Typography.SetNumeralAlignment(digits, FontNumeralAlignment.Tabular);
            panel.Children.Add(new Grid
            {
                Width = 46 * s, Height = 40 * s, Margin = panel.Children.Count == 0 ? default : upright ? new Thickness(0, 5 * s, 0, 0) : new Thickness(5 * s, 0, 0, 0),
                Children =
                {
                    new Border { CornerRadius = new CornerRadius(8 * s), Background = ink, Opacity = 0.16 },
                    new Border { CornerRadius = new CornerRadius(8 * s, 8 * s, 0, 0), Background = ink, Opacity = 0.07, Height = 20 * s, VerticalAlignment = VerticalAlignment.Top },
                    digits,
                    new Border { Height = 1, Background = soft, Opacity = 0.4, VerticalAlignment = VerticalAlignment.Center },
                },
            });
        }
        return panel;
    }

    private static Grid Ring(DateTime t, string text, Brush ink, Brush soft, double s)
    {
        double size = 58 * s, c = size / 2, r = c - 2.5 * s, turn = Math.Max(0.004, t.Minute / 60.0);
        var board = Board(size);
        board.Children.Add(Stroke(new EllipseGeometry(new Point(c, c), r, r), soft, 3 * s, 0.3));
        board.Children.Add(Stroke(new PathGeometry([new PathFigure(At(c, 0, r), [new ArcSegment(At(c, turn, r), new Size(r, r), 0, turn > 0.5, SweepDirection.Clockwise, true)], false)]), ink, 3 * s));
        var digits = Widgets.Label(text, 15.5 * s, ink);
        digits.FontWeight = FontWeights.Medium;
        return new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Children = { board, digits } };
    }

    private static Canvas Orbit(DateTime t, Brush ink, Brush soft, double size)
    {
        var board = Board(size);
        var c = size / 2;
        foreach (var r in new[] { 0.52, 0.88 }) board.Children.Add(Stroke(new EllipseGeometry(new Point(c, c), c * r, c * r), soft, 1, 0.5));
        board.Children.Add(Fill(new EllipseGeometry(new Point(c, c), size / 24, size / 24), soft));
        board.Children.Add(Fill(new EllipseGeometry(At(c, HourTurn(t), c * 0.52), size / 9, size / 9), ink));
        board.Children.Add(Fill(new EllipseGeometry(At(c, t.Minute / 60.0, c * 0.88), size / 16, size / 16), ink));
        return board;
    }

    private static Canvas Bauhaus(DateTime t, Brush ink, Brush soft, double size)
    {
        var board = Board(size);
        var c = size / 2;
        board.Children.Add(Fill(new EllipseGeometry(new Point(c, c), c, c), soft, 0.24));
        void Hand(double turn, double length, double width, Brush color)
        {
            var hand = Stroke(Line(new Point(c, c), At(c, turn, length)), color, width);
            hand.StrokeStartLineCap = hand.StrokeEndLineCap = PenLineCap.Flat;
            board.Children.Add(hand);
        }
        Hand(HourTurn(t), c * 0.58, size / 8, ink);
        Hand(t.Minute / 60.0, c * 0.94, size / 24, ink);
        board.Children.Add(Fill(new EllipseGeometry(new Point(c, c), size / 9, size / 9), Coral));
        return board;
    }

    private static FrameworkElement Outline(string hour, string minute, Brush ink, double s, bool upright)
    {
        Path Part(string text)
        {
            var words = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Widgets.Sans, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 34 * s, ink, 1);
            var shape = words.BuildGeometry(default);
            // Twice the line, cut to the inside, keeps the digits as slim as they are.
            var path = Stroke(shape, ink, 1.25 * Math.Max(1, s));
            path.StrokeLineJoin = PenLineJoin.Round;
            (path.HorizontalAlignment, path.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            shape.Transform = new TranslateTransform(1 - shape.Bounds.X, 1 - shape.Bounds.Y);
            return path;
        }
        if (!upright) return Part($"{hour}:{minute}");
        var bottom = Part(minute);
        bottom.Margin = new Thickness(0, 7 * s, 0, 0);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Part(hour), bottom } };
    }

    private static StackPanel Duo(string hour, string minute, Brush ink, Brush soft, double s, bool upright)
    {
        TextBlock Part(string text, FontWeight weight, Brush color)
        {
            var words = Widgets.Label(text, 30 * s, color);
            words.FontWeight = weight;
            System.Windows.Documents.Typography.SetNumeralAlignment(words, FontNumeralAlignment.Tabular);
            if (upright) (words.LineHeight, words.LineStackingStrategy) = (30 * s, LineStackingStrategy.BlockLineHeight);
            return words;
        }
        var second = Part(minute, FontWeights.Light, soft);
        if (!upright) second.Margin = new Thickness(5 * s, 0, 0, 0);
        return new StackPanel { Orientation = upright ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { Part(hour, FontWeights.ExtraBold, ink), second } };
    }
}
