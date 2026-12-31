using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using GameHub.Core;
using Windows.Media.Control;

namespace GameHub.App;

/// <summary>
/// What the resting bars show. One timer fires on the minute; music is announced by Windows;
/// the weather is asked for every half hour, and only while some bar shows it.
/// </summary>
public sealed class Pulse
{
    private readonly Hub _hub;
    private readonly DispatcherTimer _minute = new(DispatcherPriority.Background);
    private readonly WeatherClient _client = new(new HttpClient { Timeout = TimeSpan.FromSeconds(12) });
    private GlobalSystemMediaTransportControlsSessionManager? _media;
    private GlobalSystemMediaTransportControlsSession? _session;
    private bool _mediaAsked, _asking;
    private CityPlace? _askedFor;
    private DateTime _askedAt;

    public Pulse(Hub hub)
    {
        _hub = hub;
        _minute.Tick += (_, _) => Beat();
        hub.SettingsChanged += Beat;
    }

    public event Action? Changed;
    public WeatherNow? Weather { get; private set; }
    public string? Playing { get; private set; }
    public WeatherClient Client => _client;

    private bool Uses(WidgetKind kind) => _hub.Settings.Docks.Any(d => d.Widgets.Contains(kind));

    public void Beat()
    {
        _minute.Stop();
        var now = DateTime.Now;
        _minute.Interval = TimeSpan.FromMilliseconds(60_050 - now.Second * 1000 - now.Millisecond);
        _minute.Start();
        if (Uses(WidgetKind.Weather)) _ = AskWeatherAsync();
        if (Uses(WidgetKind.Music) && !_mediaAsked) _ = ListenAsync();
        Changed?.Invoke();
    }

    private async Task AskWeatherAsync()
    {
        var city = _hub.Settings.Weather.City;
        if (city is null) { Weather = null; return; }
        var sameCity = _askedFor is { } asked && asked.Latitude == city.Latitude && asked.Longitude == city.Longitude;
        // After a failure, try again in five minutes instead of thirty.
        if (_asking || sameCity && DateTime.UtcNow - _askedAt < TimeSpan.FromMinutes(Weather is null ? 5 : 30)) return;
        _asking = true;
        try
        {
            if (!sameCity) Weather = null;
            (_askedFor, _askedAt) = (city, DateTime.UtcNow);
            var found = await _client.GetAsync(city);
            if (found is not null) Weather = found;
            else if (Weather is { } old && DateTimeOffset.Now - old.At > TimeSpan.FromHours(3)) Weather = null;
        }
        finally { _asking = false; }
        Changed?.Invoke();
    }

    private async Task ListenAsync()
    {
        _mediaAsked = true;
        try
        {
            _media = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _media.CurrentSessionChanged += (_, _) => _ = FollowAsync();
            await FollowAsync();
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    private async Task FollowAsync()
    {
        if (_session is not null) { _session.MediaPropertiesChanged -= OnSong; _session.PlaybackInfoChanged -= OnState; }
        _session = _media?.GetCurrentSession();
        if (_session is not null) { _session.MediaPropertiesChanged += OnSong; _session.PlaybackInfoChanged += OnState; }
        await ReadSongAsync();
    }

    private void OnSong(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => _ = ReadSongAsync();
    private void OnState(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => _ = ReadSongAsync();

    private async Task ReadSongAsync()
    {
        string? song = null;
        try
        {
            if (_session is { } s && s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
                && await s.TryGetMediaPropertiesAsync() is { } p && !string.IsNullOrWhiteSpace(p.Title))
                song = string.IsNullOrWhiteSpace(p.Artist) ? p.Title : $"{p.Title}, {p.Artist}";
        }
        catch (Exception e) when (e is COMException or InvalidOperationException) { }
        await Application.Current.Dispatcher.BeginInvoke(() =>
        {
            if (song == Playing) return;
            Playing = song;
            Changed?.Invoke();
        });
    }
}

public static class Widgets
{
    public static readonly FontFamily Sans = new(new Uri("pack://application:,,,/Desklean;component/"), "./Fonts/#Albert Sans");
    public static readonly FontFamily Serif = new(new Uri("pack://application:,,,/Desklean;component/"), "./Fonts/#Instrument Serif");
    public static readonly FontFamily Dots = new(new Uri("pack://application:,,,/Desklean;component/"), "./Fonts/#Doto");

    public static readonly (WidgetKind Kind, string Name, string Sign)[] All =
    [
        (WidgetKind.Clock, "Hora", Ui.ClockIcon), (WidgetKind.Date, "Fecha", Ui.DayIcon), (WidgetKind.Weather, "Clima", Ui.CloudIcon), (WidgetKind.Moon, "Luna", Ui.MoonIcon),
        (WidgetKind.Greeting, "Saludo", Ui.GreetIcon), (WidgetKind.Music, "Música", Signs.All.First(s => s.Id == "musica").Data), (WidgetKind.Memory, "Memoria", Ui.ChipIcon),
    ];

    public static readonly (ClockStyle Style, string Name)[] Clocks =
    [
        (ClockStyle.Light, "Fina"), (ClockStyle.Bold, "Firme"), (ClockStyle.Classic, "Clásica"), (ClockStyle.Dots, "Puntos"),
        (ClockStyle.Stacked, "Apilada"), (ClockStyle.Words, "En palabras"), (ClockStyle.Analog, "Agujas"),
        (ClockStyle.Flip, "Tarjetas"), (ClockStyle.Segments, "Segmentos"), (ClockStyle.Banner, "Titular"), (ClockStyle.Split, "Partida"),
        (ClockStyle.Panel, "Con fecha"), (ClockStyle.Terminal, "Terminal"), (ClockStyle.Face, "De pared"), (ClockStyle.Icon, "Recortada"),
        (ClockStyle.Thick, "Gruesa"), (ClockStyle.Minimal, "Mínima"), (ClockStyle.Twelve, "Doce puntos"),
    ];

    /// <summary>Null when the widget has nothing to say now, so it takes no room.</summary>
    public static FrameworkElement? Make(WidgetKind kind, Hub hub, Pulse pulse, Brush ink, Brush soft, double s, bool upright, ClockStyle? clock = null)
    {
        var now = DateTime.Now;
        switch (kind)
        {
            case WidgetKind.Clock: return Clock(hub.Settings.Clock, clock ?? hub.Settings.Clock.Style, now, ink, soft, s, upright);
            case WidgetKind.Date:
                return upright
                    ? Column(Label(now.ToString("ddd", L.Culture).TrimEnd('.'), 14 * s, soft), Label(now.Day.ToString(L.Culture), 22 * s, ink))
                    : Label(Capital(now.ToString(L.T("dddd d"), L.Culture)), 16 * s, ink);
            case WidgetKind.Weather:
                if (pulse.Weather is not { } w) return hub.Settings.Weather.City is null ? Label(L.T("Elige tu ciudad"), 14 * s, soft) : null;
                var degrees = hub.Settings.Weather.Fahrenheit ? w.Celsius * 9 / 5 + 32 : w.Celsius;
                var sky = Pair(Sky(w.Kind, w.IsDay, ink, 24 * s), Label($"{Math.Round(degrees):0}°", 19 * s, ink), 8 * s, upright);
                return sky;
            case WidgetKind.Moon: return Moon(Moments.MoonPhase(DateTime.UtcNow), ink, soft, 24 * s);
            case WidgetKind.Greeting: return upright ? null : Label(Moments.Greeting(now), 16 * s, ink);
            case WidgetKind.Music:
                if (pulse.Playing is not { } song || upright) return null;
                var title = Label(song, 15 * s, ink);
                title.MaxWidth = 210 * s;
                title.TextTrimming = TextTrimming.CharacterEllipsis;
                return Pair(Bars(ink, 15 * s), title, 9 * s, false);
            case WidgetKind.Memory:
                var status = new MemoryStatus { Length = 64 };
                return GlobalMemoryStatusEx(ref status) ? Pair(Ring(status.Load / 100.0, ink, soft, 22 * s), Label($"{status.Load} %", 15 * s, ink), 8 * s, upright) : null;
            default: return null;
        }
    }

    public static FrameworkElement Clock(ClockConfig config, ClockStyle style, DateTime t, Brush ink, Brush soft, double s, bool upright)
    {
        var hour = config.TwelveHour ? (t.Hour % 12 == 0 ? 12 : t.Hour % 12).ToString(L.Culture) : t.ToString("HH", L.Culture);
        var minute = t.ToString("mm", L.Culture);
        if (Faces.Make(style, t, config.TwelveHour, hour, minute, ink, soft, s, upright) is { } drawn) return drawn;
        if (style == ClockStyle.Analog) return Dial(t, ink, soft, 44 * s);
        if (style == ClockStyle.Words)
        {
            var words = Label(Capital(Moments.InWords(t)), (upright ? 14 : 19) * s, ink);
            if (upright) { words.TextWrapping = TextWrapping.Wrap; words.TextAlignment = TextAlignment.Center; words.MaxWidth = 64 * s; }
            return words;
        }
        if (upright || style == ClockStyle.Stacked)
        {
            var size = upright ? 27 * s : 21 * s;
            var top = Digits(hour, style, size, ink);
            var bottom = Digits(minute, style, size, style == ClockStyle.Stacked ? soft : ink);
            top.LineHeight = bottom.LineHeight = size * 1.04;
            top.LineStackingStrategy = bottom.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            return Column(top, bottom);
        }
        return Digits($"{hour}:{minute}", style, 28 * s, ink);
    }

    private static TextBlock Digits(string text, ClockStyle style, double size, Brush ink)
    {
        var block = Label(text, size, ink);
        block.FontFeature();
        (block.FontFamily, block.FontWeight, block.FontSize) = style switch
        {
            ClockStyle.Bold => (Sans, FontWeights.Bold, size),
            ClockStyle.Classic => (Serif, FontWeights.Normal, size * 1.22),
            ClockStyle.Dots => (Dots, FontWeights.Black, size * 1.12),
            _ => (Sans, FontWeights.Light, size),
        };
        return block;
    }

    // Digits of one width keep the bar from changing size every minute.
    private static void FontFeature(this TextBlock block) => System.Windows.Documents.Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);

    public static TextBlock Label(string text, double size, Brush ink) => new()
    {
        Text = text, FontFamily = Sans, FontSize = size, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0], L.Culture) + text[1..];

    private static StackPanel Column(params UIElement[] parts)
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var p in parts) panel.Children.Add(p);
        return panel;
    }

    private static StackPanel Pair(FrameworkElement first, FrameworkElement second, double gap, bool upright)
    {
        first.Margin = upright ? new Thickness(0, 0, 0, gap / 2) : new Thickness(0, 0, gap, 0);
        return new StackPanel { Orientation = upright ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { first, second } };
    }

    private static Path Draw(string data, Brush ink, double size, bool fill = false)
    {
        // Every glyph is drawn on a 24 x 24 grid; the invisible corners keep that grid.
        var group = new GeometryGroup { Children = { Geometry.Parse("M0,0 M24,24"), Geometry.Parse(data) } };
        return new Path
        {
            Data = group, Width = 24, Height = 24, Stretch = Stretch.None,
            // Not a render transform: the layout would cut a small glyph before shrinking it.
            LayoutTransform = new ScaleTransform(size / 24, size / 24), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Stroke = fill ? null : ink, Fill = fill ? ink : null, StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
    }

    /// <param name="line">Width of the stroke on screen. Zero lets it grow with the drawing.</param>
    public static Path Glyph(string data, Brush ink, double size = 18, double line = 0)
    {
        var path = Draw(data, ink, size);
        if (line > 0) path.StrokeThickness = line * 24 / size;
        return path;
    }

    private static Path Sky(WeatherKind kind, bool day, Brush ink, double size)
    {
        const string cloud = "M7,18 A4,4 0 0 1 7,10 A5.5,5.5 0 0 1 17.4,9 A4.5,4.5 0 0 1 17.5,18 Z";
        const string high = "M7,14.5 A4,4 0 0 1 7,6.5 A5.5,5.5 0 0 1 17.4,5.5 A4.5,4.5 0 0 1 17.5,14.5 Z";
        return Draw(kind switch
        {
            WeatherKind.Clear when day => "M16.5,12 A4.5,4.5 0 1 1 7.5,12 A4.5,4.5 0 1 1 16.5,12 M12,2 V4 M12,20 V22 M2,12 H4 M20,12 H22 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9",
            WeatherKind.Clear => "M20,14.2 A8.5,8.5 0 1 1 9.8,4 A6.8,6.8 0 0 0 20,14.2 Z",
            WeatherKind.PartlyCloudy when day => "M8,20 A3.6,3.6 0 0 1 8,12.8 A5,5 0 0 1 17.4,12 A4,4 0 0 1 17.5,20 Z M5.2,11 A4.4,4.4 0 0 1 12.6,6.8 M8.6,1.8 V3.4 M2.4,4.6 L3.6,5.8 M1,10.4 H2.6 M14.8,4.4 L13.8,5.4",
            WeatherKind.PartlyCloudy => "M8,20 A3.6,3.6 0 0 1 8,12.8 A5,5 0 0 1 17.4,12 A4,4 0 0 1 17.5,20 Z M19.6,9.6 A5.6,5.6 0 0 1 13,3.4 A5.6,5.6 0 0 0 9.6,7.2",
            WeatherKind.Fog => high + " M5,18 H19 M8,21.5 H16",
            WeatherKind.Drizzle => high + " M9,18 V19.5 M15,18 V19.5",
            WeatherKind.Rain => high + " M8,17.8 L7,21 M12.5,17.8 L11.5,21 M17,17.8 L16,21",
            WeatherKind.Storm => high + " M12.8,14.5 L10,18.6 H13.6 L11,22.4",
            WeatherKind.Snow => high + " M8,18.4 V18.5 M12,18.4 V18.5 M16,18.4 V18.5 M10,21.6 V21.7 M14,21.6 V21.7",
            _ => cloud,
        }, ink, size);
    }

    private static Grid Moon(double phase, Brush ink, Brush soft, double size)
    {
        // The lit half plus or minus an ellipse as wide as the terminator.
        const double r = 10;
        var waxing = phase < 0.5;
        var bulge = Math.Cos(phase * 2 * Math.PI) * r;
        var outer = waxing ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
        var inner = bulge > 0 == waxing ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
        var lit = new PathGeometry([new PathFigure(new Point(12, 12 - r),
        [
            new ArcSegment(new Point(12, 12 + r), new Size(r, r), 0, false, outer, false),
            new ArcSegment(new Point(12, 12 - r), new Size(Math.Max(0.01, Math.Abs(bulge)), r), 0, false, inner, false),
        ], true)]);
        var scale = new ScaleTransform(size / 24, size / 24);
        return new Grid
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            ToolTip = Moments.MoonName(phase),
            Children =
            {
                new Path { Data = new EllipseGeometry(new Point(12, 12), r, r), Stroke = soft, StrokeThickness = 1, Opacity = 0.6, RenderTransform = scale },
                new Path { Data = lit, Fill = ink, RenderTransform = scale },
            },
        };
    }

    private static Path Bars(Brush ink, double size) => Draw("M4,10 V20 M10,4 V20 M16,13 V20 M22,7 V20", ink, size);

    private static Grid Ring(double share, Brush ink, Brush soft, double size)
    {
        var angle = Math.Clamp(share, 0.01, 0.999) * 2 * Math.PI;
        var arc = new PathGeometry([new PathFigure(new Point(12, 2.5),
            [new ArcSegment(new Point(12 + 9.5 * Math.Sin(angle), 12 - 9.5 * Math.Cos(angle)), new Size(9.5, 9.5), 0, share > 0.5, SweepDirection.Clockwise, true)], false)]);
        var scale = new ScaleTransform(size / 24, size / 24);
        return new Grid
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, ToolTip = L.T("Memoria en uso"),
            Children =
            {
                new Path { Data = new EllipseGeometry(new Point(12, 12), 9.5, 9.5), Stroke = soft, Opacity = 0.35, StrokeThickness = 2.6, RenderTransform = scale },
                new Path { Data = arc, Stroke = ink, StrokeThickness = 2.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = scale },
            },
        };
    }

    private static Grid Dial(DateTime t, Brush ink, Brush soft, double size)
    {
        static Point At(double turn, double length) => new(12 + length * Math.Sin(turn * 2 * Math.PI), 12 - length * Math.Cos(turn * 2 * Math.PI));
        var marks = new GeometryGroup();
        for (var i = 0; i < 12; i++) marks.Children.Add(new LineGeometry(At(i / 12.0, i % 3 == 0 ? 9 : 10), At(i / 12.0, 11)));
        var hands = new GeometryGroup
        {
            Children = { new LineGeometry(new Point(12, 12), At((t.Hour % 12 + t.Minute / 60.0) / 12, 5)), new LineGeometry(new Point(12, 12), At(t.Minute / 60.0, 8.2)) },
        };
        var scale = new ScaleTransform(size / 24, size / 24);
        return new Grid
        {
            Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new Path { Data = marks, Stroke = soft, StrokeThickness = 0.8, RenderTransform = scale },
                new Path { Data = hands, Stroke = ink, StrokeThickness = 1.3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = scale },
            },
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus { public uint Length, Load; public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, Extended; }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
