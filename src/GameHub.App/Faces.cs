using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// The clocks that are drawn, and not only written. They use nothing but the ink of the glass: what is solid is ink,
/// and what is written on it is a hole through which the glass shows.
/// </summary>
internal static class Faces
{
    private static readonly FontFamily Narrow = new(new Uri("pack://application:,,,/Desklean;component/"), "./Fonts/#Bebas Neue");
    private static readonly FontFamily Code = new("Cascadia Mono, Consolas, Courier New");

    /// <summary>Null for the styles that are plain digits.</summary>
    public static FrameworkElement? Make(ClockStyle style, DateTime t, bool twelve, string hour, string minute, Brush ink, Brush soft, double s, bool upright)
    {
        FrameworkElement? face = style switch
        {
            ClockStyle.Flip => Flip(t, twelve, hour, minute, ink, soft, upright),
            ClockStyle.Segments => Segments(t, twelve, hour, minute, ink, soft, upright),
            ClockStyle.Face => Face(t, ink, soft),
            ClockStyle.Icon => Icon(t, ink),
            ClockStyle.Thick => Thick(t, ink),
            ClockStyle.Minimal => Minimal(t, ink, soft),
            ClockStyle.Twelve => Twelve(t, ink, soft),
            ClockStyle.Panel => Strip(t, twelve, hour, minute, ink, soft, upright),
            ClockStyle.Banner => Banner(t, hour, minute, ink, soft, upright),
            ClockStyle.Terminal => Terminal(hour, minute, ink, soft, upright),
            ClockStyle.Split => Split(hour, minute, ink, upright),
            _ => null,
        };
        if (face is null) return null;
        (face.HorizontalAlignment, face.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        face.LayoutTransform = new ScaleTransform(s, s);
        return face;
    }

    // ---- To draw with ----

    private static string Half(DateTime t) => t.Hour < 12 ? "AM" : "PM";
    private static double HourTurn(DateTime t) => (t.Hour % 12 + t.Minute / 60.0) / 12;
    private static double MinuteTurn(DateTime t) => t.Minute / 60.0;
    private static Point At(double c, double turn, double length) => new(c + length * Math.Sin(turn * 2 * Math.PI), c - length * Math.Cos(turn * 2 * Math.PI));
    private static EllipseGeometry Dot(Point at, double r) => new(at, r, r);
    private static RectangleGeometry Box(double x, double y, double w, double h, double round = 0) => new(new Rect(x, y, w, h), round, round);
    private static Path Fill(Geometry shape, Brush ink, double opacity = 1) => new() { Data = shape, Fill = ink, Opacity = opacity };
    private static Geometry Without(Geometry whole, Geometry hole) => new CombinedGeometry(GeometryCombineMode.Exclude, whole, hole);

    private static Canvas Board(double width, double height, params UIElement[] parts)
    {
        var board = new Canvas { Width = width, Height = height };
        foreach (var part in parts) board.Children.Add(part);
        return board;
    }

    private static Geometry Bar(Point a, Point b, double width, PenLineCap ends = PenLineCap.Round) =>
        new LineGeometry(a, b).GetWidenedPathGeometry(new Pen(Brushes.Black, width) { StartLineCap = ends, EndLineCap = ends });

    private static GeometryGroup Group(IEnumerable<Geometry> parts) => new() { Children = [.. parts], FillRule = FillRule.Nonzero };

    /// <summary>Written with each character in the middle of a place of its own, so that nothing moves when the time does.</summary>
    /// <param name="pitch">From one character to the next. Null follows the font.</param>
    private static GeometryGroup Written(string text, FontFamily font, FontWeight weight, double size, Point middle, double? pitch = null)
    {
        Geometry Shape(string words) => new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font, FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.Black, 1).BuildGeometry(default);
        var zero = Shape("0").Bounds;
        var y = middle.Y - zero.Y - zero.Height / 2;
        var parts = pitch is null ? [text] : text.Select(c => c.ToString()).ToArray();
        return Group(parts.Select((part, i) =>
        {
            var shape = Shape(part);
            var center = middle.X + (i - (parts.Length - 1) / 2.0) * (pitch ?? 0);
            shape.Transform = new TranslateTransform(center - shape.Bounds.X - shape.Bounds.Width / 2, y);
            return shape;
        }));
    }

    private static TextBlock Say(string text, double size, Brush ink, FontWeight weight, FontFamily? font = null, double? line = null)
    {
        var words = Widgets.Label(text, size, ink);
        words.FontWeight = weight;
        if (font is not null) words.FontFamily = font;
        Typography.SetNumeralAlignment(words, FontNumeralAlignment.Tabular);
        if (line is { } height) (words.LineHeight, words.LineStackingStrategy) = (height, LineStackingStrategy.BlockLineHeight);
        return words;
    }

    private static StackPanel Stack(Orientation way, params UIElement[] parts)
    {
        var panel = new StackPanel { Orientation = way, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var part in parts) panel.Children.Add(part);
        return panel;
    }

    private static T Off<T>(T e, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
    {
        e.Margin = new Thickness(left, top, right, bottom);
        return e;
    }

    /// <summary>Capitals with air between them. WPF has no letter spacing.</summary>
    private static string Airy(string text) => string.Join('\u200A', text.ToUpper(L.Culture).ToCharArray());
    private static string Month(DateTime t) => t.ToString("MMM", L.Culture).TrimEnd('.').ToUpper(L.Culture);
    private static string Day(DateTime t) => t.ToString("ddd", L.Culture).TrimEnd('.').ToUpper(L.Culture);

    // ---- With digits ----

    /// <summary>Two leaves cut through the middle, digits and all, as in the clocks of the stations.</summary>
    private static Canvas Flip(DateTime t, bool twelve, string hour, string minute, Brush ink, Brush soft, bool upright)
    {
        double w = twelve ? 57 : 50, h = 48, gap = 5, cut = 1.4;
        var board = upright ? Board(w, 2 * h + gap) : Board(2 * w + gap, h);
        void Leaf(string text, double x, double y, bool first)
        {
            var slit = Box(x - 1, y + h / 2 - cut / 2, w + 2, cut);
            var card = Box(x, y, w, h, 9);
            board.Children.Add(Fill(Without(card, Box(x - 1, y + h / 2 - cut / 2, w + 2, h)), ink, 0.2));
            board.Children.Add(Fill(Without(card, Box(x - 1, y - 1, w + 2, h / 2 + cut / 2 + 1)), ink, 0.13));
            // The half of the day has its own corner, so the digits leave it room.
            board.Children.Add(Fill(Without(Written(text, Narrow, FontWeights.Normal, 51, new Point(x + w / 2 + (twelve && first ? 4.5 : 0), y + h / 2), 20.5), slit), ink));
            if (twelve && first) board.Children.Add(Fill(Written(Half(t), Narrow, FontWeights.Normal, 9.5, new Point(x + 8.5, y + 9.5)), soft));
        }
        Leaf(hour, 0, 0, true);
        if (upright) Leaf(minute, 0, h + gap, false); else Leaf(minute, w + gap, 0, false);
        return board;
    }

    // Which bars of a digit are lit: top, both on the right, bottom, both on the left, middle.
    private static readonly int[] Lit = [0b0111111, 0b0000110, 0b1011011, 0b1001111, 0b1100110, 0b1101101, 0b1111101, 0b0000111, 0b1111111, 0b1101111];

    /// <summary>A liquid crystal display: what is off can still be made out.</summary>
    private static Canvas Segments(DateTime t, bool twelve, string hour, string minute, Brush ink, Brush soft, bool upright)
    {
        const double w = 18, h = 32, thick = 3.8, step = w + 4.5;
        List<Geometry> on = [], off = [];
        void Digit(char c, double x, double y)
        {
            var lit = char.IsAsciiDigit(c) ? Lit[c - '0'] : 0;
            double m = thick / 2, gap = 0.5;
            Point a = new(x + m, y + m), b = new(x + w - m, y + m), d = new(x + w - m, y + h / 2), e = new(x + m, y + h / 2), f = new(x + w - m, y + h - m), g = new(x + m, y + h - m);
            (Point, Point)[] bars = [(a, b), (b, d), (d, f), (g, f), (e, g), (a, e), (e, d)];
            for (var i = 0; i < bars.Length; i++)
            {
                var (from, to) = bars[i];
                var along = to - from;
                along.Normalize();
                Vector side = new(-along.Y * m, along.X * m);
                Point start = from + along * gap, end = to - along * gap;
                var bar = new PathGeometry([new PathFigure(start, new[] { start + along * m + side, end - along * m + side, end, end - along * m - side, start + along * m - side }.Select(p => new LineSegment(p, false)), true)]);
                ((lit >> i & 1) == 1 ? on : off).Add(bar);
            }
        }
        // A place without a digit stays there, unlit.
        hour = hour.PadLeft(2);
        for (var i = 0; i < 2; i++)
        {
            Digit(hour[i], i * step, 0);
            if (upright) Digit(minute[i], i * step, h + 7); else Digit(minute[i], 2 * step + 7.5 + i * step, 0);
        }
        var right = upright ? 2 * step - 4.5 : 4 * step + 7.5 - 4.5;
        if (!upright) foreach (var y in new[] { 0.32, 0.68 }) on.Add(Box(2 * step - 0.5, h * y - 1.8, 3.6, 3.6));
        void Sign(string text, bool lit, double x, double y) => (lit ? on : off).Add(Written(text, Widgets.Sans, FontWeights.Bold, 8.5, new Point(x, y)));

        double width = right, height = upright ? 2 * h + 7 : h;
        if (upright)
        {
            if (twelve) { height += 14; foreach (var (half, x) in new[] { ("AM", 0.25), ("PM", 0.75) }) Sign(half, Half(t) == half, width * x, height - 4); }
        }
        else
        {
            if (twelve) { width += 19; foreach (var (half, y) in new[] { ("AM", 5.0), ("PM", h - 5) }) Sign(half, Half(t) == half, width - 7, y); }
            height += 14;
            for (var i = 0; i < 7; i++)
            {
                var day = (DayOfWeek)(((int)L.Culture.DateTimeFormat.FirstDayOfWeek + i) % 7);
                Sign(L.Culture.DateTimeFormat.GetShortestDayName(day)[..1].ToUpper(L.Culture), day == t.DayOfWeek, 5 + i * (width - 10) / 6, height - 4);
            }
        }
        return Board(width, height, Fill(Group(off), soft, 0.22), Fill(Group(on), ink));
    }

    /// <summary>The day and the time in one line.</summary>
    private static Border Strip(DateTime t, bool twelve, string hour, string minute, Brush ink, Brush soft, bool upright)
    {
        StackPanel Two(string above, string below) => Stack(Orientation.Vertical, Say(above, 10, soft, FontWeights.Medium, line: 13), Say(below, 10, soft, FontWeights.Medium, line: 13));
        var day = Say(t.ToString("dd", L.Culture), upright ? 20 : 27, ink, FontWeights.Light);
        var inside = upright
            ? Stack(Orientation.Vertical, Say(Day(t), 10, soft, FontWeights.Medium), day, Off(new Border { Width = 26, Height = 1, Background = soft, Opacity = 0.4 }, top: 5, bottom: 5), Say(hour, 25, ink, FontWeights.Light, line: 26), Say(minute, 25, ink, FontWeights.Light, line: 26))
            : Stack(Orientation.Horizontal, day, Off(Two(Month(t), Day(t)), left: 9, right: 17), Say($"{hour}:{minute}", 27, ink, FontWeights.Light));
        if (twelve) inside.Children.Add(upright ? Say(Half(t), 10, soft, FontWeights.Medium) : Off(Say(Half(t), 10, soft, FontWeights.Medium), left: 9));
        return new Border
        {
            CornerRadius = new CornerRadius(11), Padding = upright ? new Thickness(9, 8, 9, 8) : new Thickness(14, 4, 14, 5), Child = inside,
            Background = Ui.Frozen(new SolidColorBrush(((SolidColorBrush)ink).Color) { Opacity = 0.1 }),
        };
    }

    /// <summary>The time as a headline, with the date under it.</summary>
    private static StackPanel Banner(DateTime t, string hour, string minute, Brush ink, Brush soft, bool upright) => upright
        ? Stack(Orientation.Vertical, Say(hour, 32, ink, FontWeights.Bold, line: 32), Say(minute, 32, ink, FontWeights.Bold, line: 32), Off(Say(Airy($"{t.Day} {Month(t)}"), 9.5, soft, FontWeights.Bold), top: 5))
        : Stack(Orientation.Vertical, Say($"{hour}:{minute}", 34, ink, FontWeights.Bold, line: 33), Off(Say(Airy(t.ToString(L.T("d 'de' MMMM"), L.Culture)), 9.5, soft, FontWeights.Bold), top: 2));

    private static Border Terminal(string hour, string minute, Brush ink, Brush soft, bool upright)
    {
        var caret = new Rectangle { Width = 8, Height = 2, Fill = ink, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3, 0, 0, 5) };
        TextBlock Row(string text) => Say(text, 25, ink, FontWeights.Normal, Code, 27);
        var order = Say(upright ? "$" : "$ time", 10, soft, FontWeights.Normal, Code, 13);
        order.HorizontalAlignment = HorizontalAlignment.Left;
        return new Border
        {
            CornerRadius = new CornerRadius(7), BorderBrush = soft, BorderThickness = new Thickness(1), Padding = upright ? new Thickness(11, 5, 11, 5) : new Thickness(12, 4, 12, 3),
            Child = upright ? Stack(Orientation.Vertical, order, Row(hour), Row(minute)) : Stack(Orientation.Vertical, order, Stack(Orientation.Horizontal, Row($"{hour}:{minute}"), caret)),
        };
    }

    /// <summary>One half of glass and another of ink, with the minutes cut out of it.</summary>
    private static Canvas Split(string hour, string minute, Brush ink, bool upright)
    {
        double w = upright ? 52 : 100, h = upright ? 88 : 46;
        var whole = Box(0, 0, w, h, 10);
        var (first, second) = upright ? (Box(0, 0, w, h / 2), Box(0, h / 2, w, h / 2)) : (Box(0, 0, w / 2, h), Box(w / 2, 0, w / 2, h));
        Point Middle(RectangleGeometry half) => new(half.Rect.X + half.Rect.Width / 2, half.Rect.Y + half.Rect.Height / 2);
        GeometryGroup Number(string text, RectangleGeometry half) => Written(text, Widgets.Sans, FontWeights.Bold, 30, Middle(half), 18);
        return Board(w, h, Fill(Without(whole, second), ink, 0.15), Fill(Number(hour, first), ink), Fill(Without(Without(whole, first), Number(minute, second)), ink));
    }

    // ---- With hands ----

    /// <summary>A wall clock: every minute, four numbers and hands that end in a point.</summary>
    private static Canvas Face(DateTime t, Brush ink, Brush soft)
    {
        const double size = 60, c = size / 2;
        Geometry Marks(Func<int, bool> which, double from, double width) => Group(Enumerable.Range(0, 60).Where(which).Select(i => Bar(At(c, i / 60.0, from), At(c, i / 60.0, c - 0.5), width, PenLineCap.Flat)));
        Geometry Hand(double turn, double length, double wide)
        {
            Vector along = At(0, turn, 1) - default(Point), side = new(-along.Y * wide / 2, along.X * wide / 2);
            Point center = new(c, c), tail = center - along * 5;
            return new PathGeometry([new PathFigure(tail - side * 0.8, new[] { center + along * length, tail + side * 0.8 }.Select(p => new LineSegment(p, false)), true)]);
        }
        var board = Board(size, size, Fill(Marks(i => i % 5 != 0, c - 2.2, 0.6), soft, 0.75), Fill(Marks(i => i % 5 == 0, c - 4, 1.3), ink));
        foreach (var (number, turn) in new[] { ("12", 0.0), ("3", 0.25), ("6", 0.5), ("9", 0.75) }) board.Children.Add(Fill(Written(number, Widgets.Sans, FontWeights.Medium, 10, At(c, turn, c - 10)), soft));
        board.Children.Add(Fill(Group([Hand(HourTurn(t), 16, 5), Hand(MinuteTurn(t), 25, 4), Dot(new Point(c, c), 2.6)]), ink));
        return board;
    }

    /// <summary>A solid tile, like the icon of an app, with the clock cut out of it.</summary>
    private static Canvas Icon(DateTime t, Brush ink)
    {
        const double size = 52, c = size / 2;
        var clock = Group(Enumerable.Range(0, 12).Select(i => Bar(At(c, i / 12.0, i % 3 == 0 ? 16.5 : 18.5), At(c, i / 12.0, 20.5), 1.7))
            .Append(Bar(new Point(c, c), At(c, HourTurn(t), 9.5), 3.6)).Append(Bar(new Point(c, c), At(c, MinuteTurn(t), 15), 2.6)).Append(Dot(new Point(c, c), 3)));
        return Board(size, size, Fill(Without(Box(0, 0, size, size, 14), clock), ink));
    }

    private static Canvas Thick(DateTime t, Brush ink)
    {
        const double size = 54, c = size / 2;
        var middle = new Point(c, c);
        return Board(size, size, Fill(Without(Dot(middle, c), Dot(middle, c - 4.5)), ink), Fill(Dot(middle, c - 4.5), ink, 0.1),
            Fill(Without(Group([Bar(middle, At(c, HourTurn(t), 12), 5.4, PenLineCap.Flat), Bar(middle, At(c, MinuteTurn(t), 18.5), 4, PenLineCap.Flat), Dot(middle, 4.8)]), Dot(middle, 1.7)), ink));
    }

    /// <summary>One disc on another, and hardly a mark.</summary>
    private static Canvas Minimal(DateTime t, Brush ink, Brush soft)
    {
        const double size = 56, c = size / 2;
        var middle = new Point(c, c);
        Geometry Mark(int quarter) => Bar(At(c, quarter / 4.0, c - 6.5), At(c, quarter / 4.0, c - 3), 1.6, PenLineCap.Flat);
        return Board(size, size, Fill(Dot(middle, c), ink, 0.13), Fill(Dot(middle, c * 0.6), ink, 0.13), Fill(Mark(0), ink), Fill(Group([Mark(1), Mark(2), Mark(3)]), soft, 0.7),
            Fill(Group([Bar(At(c, HourTurn(t) + 0.5, 3.5), At(c, HourTurn(t), 11), 2.2), Bar(At(c, MinuteTurn(t) + 0.5, 3.5), At(c, MinuteTurn(t), 18), 1.7), Dot(middle, 2.6)]), ink));
    }

    /// <summary>Twelve dots and two hands, with no edge.</summary>
    private static Canvas Twelve(DateTime t, Brush ink, Brush soft)
    {
        const double size = 58, c = size / 2;
        return Board(size, size, Fill(Group(Enumerable.Range(0, 12).Where(i => i % 3 != 0).Select(i => Dot(At(c, i / 12.0, c - 2.4), 1.8))), soft), Fill(Group(Enumerable.Range(0, 4).Select(i => Dot(At(c, i / 4.0, c - 2.4), 2.3))), ink),
            Fill(Group([Bar(new Point(c, c), At(c, HourTurn(t), 12), 3.4), Bar(new Point(c, c), At(c, MinuteTurn(t), 19.5), 2.6)]), ink));
    }
}
