using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GameHub.Core;

namespace GameHub.App;

/// <summary>Small pieces shared by everything drawn on glass.</summary>
public static class Ui
{
    public const string SearchIcon = "M17,11 A6,6 0 1 1 5,11 A6,6 0 1 1 17,11 M15.5,15.5 L20,20";
    public const string TuneIcon = "M4,7 H13 M17,7 H20 M4,17 H7 M11,17 H20 M17,7 A2,2 0 1 1 13,7 A2,2 0 1 1 17,7 M11,17 A2,2 0 1 1 7,17 A2,2 0 1 1 11,17";
    public const string GearIcon = "M10.3,5.6 L10.6,3.3 L13.4,3.3 L13.7,5.6 L15.3,6.3 L17.2,4.9 L19.1,6.8 L17.7,8.7 L18.4,10.3 L20.7,10.6 L20.7,13.4 L18.4,13.7 L17.7,15.3 L19.1,17.2 L17.2,19.1 L15.3,17.7 L13.7,18.4 L13.4,20.7 L10.6,20.7 L10.3,18.4 L8.7,17.7 L6.8,19.1 L4.9,17.2 L6.3,15.3 L5.6,13.7 L3.3,13.4 L3.3,10.6 L5.6,10.3 L6.3,8.7 L4.9,6.8 L6.8,4.9 L8.7,6.3 Z M14.8,12 A2.8,2.8 0 1 1 9.2,12 A2.8,2.8 0 1 1 14.8,12";
    public const string PinIcon = "M9,4.5 H15 M10,4.5 V10 L7,14 H17 L14,10 V4.5 M12,14 V20";
    public const string CloseIcon = "M6,6 L18,18 M18,6 L6,18";
    public const string PlusIcon = "M12,5 V19 M5,12 H19";
    public const string CopyIcon = "M11,8 H17 A3,3 0 0 1 20,11 V17 A3,3 0 0 1 17,20 H11 A3,3 0 0 1 8,17 V11 A3,3 0 0 1 11,8 M4,15 V7 A3,3 0 0 1 7,4 H15";
    public const string GridIcon = "M5,5 H10 V10 H5 Z M14,5 H19 V10 H14 Z M5,14 H10 V19 H5 Z M14,14 H19 V19 H14 Z";
    public const string UpIcon = "M7,14 L12,9 L17,14";
    public const string DownIcon = "M7,10 L12,15 L17,10";
    public const string LeftIcon = "M14,7 L9,12 L14,17";
    public const string RightIcon = "M10,7 L15,12 L10,17";
    public const string PointerIcon = "M6,4.5 L18.5,11 L13,12.8 L10.6,18.5 Z";
    public const string PenIcon = "M4.5,19.5 L5.5,15.5 L16,5 L19,8 L8.5,18.5 Z M14,7 L17,10";
    public const string EraserIcon = "M8.5,19 L4.3,14.8 A1.6,1.6 0 0 1 4.3,12.5 L12.3,4.5 A1.6,1.6 0 0 1 14.6,4.5 L19.5,9.4 A1.6,1.6 0 0 1 19.5,11.7 L12.2,19 Z M8.3,8.5 L15.5,15.7 M12.2,19 H20";
    public const string UndoIcon = "M8.5,5 L4.5,9 L8.5,13 M4.5,9 H14.5 A5,5 0 0 1 14.5,19 H9";
    public const string RedoIcon = "M15.5,5 L19.5,9 L15.5,13 M19.5,9 H9.5 A5,5 0 0 0 9.5,19 H15";
    public const string NoteIcon = "M6,4.5 H18 A1.5,1.5 0 0 1 19.5,6 V14 L14,19.5 H6 A1.5,1.5 0 0 1 4.5,18 V6 A1.5,1.5 0 0 1 6,4.5 Z M19.5,14 H14 V19.5";
    public const string KeyIcon = "M12.5,15.5 A4,4 0 1 1 4.5,15.5 A4,4 0 1 1 12.5,15.5 M11.4,12.6 L19.5,4.5 M16,8 L19,11";
    public const string SeeIcon = "M3,12 C6,7.5 9,6 12,6 C15,6 18,7.5 21,12 C18,16.5 15,18 12,18 C9,18 6,16.5 3,12 Z M14.5,12 A2.5,2.5 0 1 1 9.5,12 A2.5,2.5 0 1 1 14.5,12";
    public const string HideIcon = "M3,10 C6,14 9,15.5 12,15.5 C15,15.5 18,14 21,10 M12,15.5 V19 M6.5,13.8 L4.8,16.8 M17.5,13.8 L19.2,16.8";
    public const string FrontIcon = "M12,4 L20,8.5 L12,13 L4,8.5 Z M4,12.2 L12,16.7 L20,12.2 M4,15.8 L12,20.3 L20,15.8";
    public const string DropperIcon = "M13.2,7.2 L16.8,10.8 M12,6 L18,12 M14.6,8.6 L17,5.4 A1.6,1.6 0 0 1 19.4,7.6 L15.6,9.6 M13.4,8.6 L5.6,16.4 L4.8,19.2 L7.6,18.4 L15.4,10.6";
    public const string PlaceIcon = "M12,20.5 C7.5,15.5 5.5,12.5 5.5,9.8 A6.5,6.5 0 0 1 18.5,9.8 C18.5,12.5 16.5,15.5 12,20.5 Z M14.4,9.8 A2.4,2.4 0 1 1 9.6,9.8 A2.4,2.4 0 1 1 14.4,9.8";
    public const string BarIcon = "M6.5,8 H17.5 A4,4 0 0 1 17.5,16 H6.5 A4,4 0 0 1 6.5,8 Z M7.5,12 V12.05 M11,12 H16.5";
    public const string DropIcon = "M12,3.5 C15.5,8 18,11 18,14.3 A6,6 0 0 1 6,14.3 C6,11 8.5,8 12,3.5 Z M9,14.6 A3,3 0 0 0 11.6,17.4";
    public const string TabsIcon = "M4,8.5 V6.5 A1.5,1.5 0 0 1 5.5,5 H9 A1.5,1.5 0 0 1 10.5,6.5 V8.5 H18.5 A1.5,1.5 0 0 1 20,10 V17.5 A1.5,1.5 0 0 1 18.5,19 H5.5 A1.5,1.5 0 0 1 4,17.5 Z M13.5,5.5 H16 M18.8,5.5 H19.5";
    public const string SizeIcon = "M5,10 V5 H10 M19,14 V19 H14 M5,5 L10.5,10.5 M19,19 L13.5,13.5";
    public const string WideIcon = "M4,6 V18 M20,6 V18 M7,12 H17 M9.5,9.5 L7,12 L9.5,14.5 M14.5,9.5 L17,12 L14.5,14.5";
    public const string TallIcon = "M6,4 H18 M6,20 H18 M12,7 V17 M9.5,9.5 L12,7 L14.5,9.5 M9.5,14.5 L12,17 L14.5,14.5";
    public const string StarIcon = "M12,4 L14.4,9.2 L20,9.9 L15.9,13.7 L17,19.3 L12,16.5 L7,19.3 L8.1,13.7 L4,9.9 L9.6,9.2 Z";
    public const string GapIcon = "M4,20 H20 M12,4 V15.5 M9,7 L12,4 L15,7 M9,12.5 L12,15.5 L15,12.5";
    public const string ShapeIcon = "M10.5,8 A3.5,3.5 0 1 1 3.5,8 A3.5,3.5 0 1 1 10.5,8 M15,4.5 H19 A1.5,1.5 0 0 1 20.5,6 V10 A1.5,1.5 0 0 1 19,11.5 H15 A1.5,1.5 0 0 1 13.5,10 V6 A1.5,1.5 0 0 1 15,4.5 Z M4,18 H20";
    public const string ClockIcon = "M20,12 A8,8 0 1 1 4,12 A8,8 0 1 1 20,12 M12,7.5 V12 L15,14";
    public const string DayIcon = "M6,5.5 H18 A2,2 0 0 1 20,7.5 V17.5 A2,2 0 0 1 18,19.5 H6 A2,2 0 0 1 4,17.5 V7.5 A2,2 0 0 1 6,5.5 Z M4,10 H20 M8.5,3.5 V7 M15.5,3.5 V7";
    public const string CloudIcon = "M7,18 A4,4 0 0 1 7,10 A5.5,5.5 0 0 1 17.4,9 A4.5,4.5 0 0 1 17.5,18 Z";
    public const string MoonIcon = "M20,14.2 A8.5,8.5 0 1 1 9.8,4 A6.8,6.8 0 0 0 20,14.2 Z";
    public const string GreetIcon = "M6,5 H18 A2.5,2.5 0 0 1 20.5,7.5 V13.5 A2.5,2.5 0 0 1 18,16 H11 L7,19.5 V16 H6 A2.5,2.5 0 0 1 3.5,13.5 V7.5 A2.5,2.5 0 0 1 6,5 Z M8,10.5 H16";
    public const string RepeatIcon = "M5,11 A7,7 0 0 1 17.5,7.5 L19.5,9.5 M19.5,5 V9.5 H15 M19,13 A7,7 0 0 1 6.5,16.5 L4.5,14.5 M4.5,19 V14.5 H9";
    public const string SunIcon = "M16.5,12 A4.5,4.5 0 1 1 7.5,12 A4.5,4.5 0 1 1 16.5,12 M12,2.5 V4 M12,20 V21.5 M2.5,12 H4 M20,12 H21.5 M5.3,5.3 L6.3,6.3 M17.7,17.7 L18.7,18.7 M5.3,18.7 L6.3,17.7 M17.7,6.3 L18.7,5.3";
    public const string BlurIcon = "M6,6 V6.05 M12,6 V6.05 M18,6 V6.05 M6,12 V12.05 M18,12 V12.05 M6,18 V18.05 M12,18 V18.05 M18,18 V18.05 M14,12 A2,2 0 1 1 10,12 A2,2 0 1 1 14,12";
    public const string BendIcon = "M8,4 C4.5,9 4.5,15 8,20 M16,4 C19.5,9 19.5,15 16,20 M8,4 H16 M8,20 H16 M2,12 H4 M20,12 H22";
    public const string PrismIcon = "M12,5 L19.5,18.5 H4.5 Z M2,13.5 L8,12 M16,11.5 L22,9.5 M17,14 L22,13.5";
    public const string RimIcon = "M19.5,12 A7.5,7.5 0 1 1 4.5,12 A7.5,7.5 0 1 1 19.5,12 M8,12 A4,4 0 0 1 12,8";
    public const string ShadeIcon = "M16,5 A6,6 0 1 1 6,11 A6,6 0 0 1 16,5 M8.5,20 H19 M19,11 C19,15 16,17.5 12.5,17.5";
    public const string RoundIcon = "M5,19.5 V13 A8,8 0 0 1 13,5 H19.5";
    public const string SoundIcon = "M4,9.5 H7.5 L12,5.5 V18.5 L7.5,14.5 H4 Z M15.2,9 C16.6,10.6 16.6,13.4 15.2,15 M17.8,6.5 C20.6,9.6 20.6,14.4 17.8,17.5";
    public const string ChipIcon = "M7,7 H17 V17 H7 Z M10,10 H14 V14 H10 Z M9.5,3.5 V7 M14.5,3.5 V7 M9.5,17 V20.5 M14.5,17 V20.5 M3.5,9.5 H7 M3.5,14.5 H7 M17,9.5 H20.5 M17,14.5 H20.5";
    public const string FlowIcon = "M3,9 C6,5.5 9,5.5 12,9 C15,12.5 18,12.5 21,9 M3,15.5 C6,12 9,12 12,15.5 C15,19 18,19 21,15.5";
    public const string PaletteIcon = "M12,4 C7,4 3.8,7.6 3.8,12 C3.8,16.6 7.4,20 11.6,20 C13.4,20 13.8,18.8 13.2,17.6 C12.5,16.2 13.4,14.8 15,14.8 H17.2 C19.2,14.8 20.2,13.4 20.2,11.6 C20.2,7.2 16.6,4 12,4 Z M8,11.5 V11.55 M11,8 V8.05 M15.5,8.8 V8.85";
    public const string OpenIcon = "M5,14.5 V17 A2,2 0 0 0 7,19 H17 A2,2 0 0 0 19,17 V14.5 M8,9 L12,5 L16,9 M12,5 V14.5";
    public const string GlobeIcon = "M20,12 A8,8 0 1 1 4,12 A8,8 0 1 1 20,12 M4,12 H20 M12,4 C8.5,8 8.5,16 12,20 C15.5,16 15.5,8 12,4";
    public const string DegreeIcon = "M10,14 V6 A2,2 0 0 1 14,6 V14 A4,4 0 1 1 10,14 M12,10 V16.5 M17.5,6 H19.5 M17.5,10 H19";
    public const string MoveIcon = "M12,3.5 V20.5 M3.5,12 H20.5 M9.5,6 L12,3.5 L14.5,6 M9.5,18 L12,20.5 L14.5,18 M6,9.5 L3.5,12 L6,14.5 M18,9.5 L20.5,12 L18,14.5";
    public const string MoreIcon = "M6,11.4 V12.6 M12,11.4 V12.6 M18,11.4 V12.6";

    public static readonly QuinticEase Ease = Frozen(new QuinticEase { EasingMode = EasingMode.EaseOut });

    public static readonly DependencyProperty RoundProperty = DependencyProperty.RegisterAttached("Round", typeof(CornerRadius), typeof(Ui), new PropertyMetadata(new CornerRadius(12)));
    public static CornerRadius GetRound(DependencyObject o) => (CornerRadius)o.GetValue(RoundProperty);
    public static void SetRound(DependencyObject o, CornerRadius value) => o.SetValue(RoundProperty, value);

    public static T Frozen<T>(T item) where T : Freezable { item.Freeze(); return item; }
    public static SolidColorBrush Brush(Color c) => Frozen(new SolidColorBrush(c));
    public static Style Look(string key) => (Style)Application.Current.Resources[key];

    /// <summary>Ink for the glass of one window: white over dark wallpapers, black over bright ones.</summary>
    public static void Tone(ResourceDictionary r, bool light)
    {
        var ink = light ? Color.FromRgb(0x0D, 0x0F, 0x13) : Colors.White;
        r["GlassInk"] = Brush(ink);
        r["GlassSoft"] = Brush(Color.FromArgb((byte)(light ? 0xDC : 0xD0), ink.R, ink.G, ink.B));
        r["GlassFill"] = Brush(Color.FromArgb((byte)(light ? 0x1A : 0x1F), ink.R, ink.G, ink.B));
        r["GlassFill2"] = Brush(Color.FromArgb((byte)(light ? 0x2E : 0x38), ink.R, ink.G, ink.B));
        r["GlassOnInk"] = Brush(light ? Colors.White : Color.FromRgb(0x10, 0x11, 0x14));
    }

    public static T Paint<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
    {
        element.SetResourceReference(property, key);
        return element;
    }

    public static Button Press(object content, string name, Action click, string style = "GlassButton")
    {
        var button = new Button { Content = content, Style = Look(style) };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button IconPress(string glyph, string name, Action click, double size = 36, double icon = 22)
    {
        var button = Press(Icon(glyph, icon), name, click);
        (button.Width, button.Height, button.ToolTip) = (size, size, name);
        SetRound(button, new CornerRadius(size / 2));
        return button;
    }

    /// <summary>A glyph that takes the ink of the control it sits in.</summary>
    public static FrameworkElement Icon(string data, double size, double line = 0)
    {
        var path = Widgets.Glyph(data, Brushes.White, size, line);
        path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("(TextElement.Foreground)") { RelativeSource = System.Windows.Data.RelativeSource.Self });
        return path;
    }

    public static TextBlock Words(string text, double size, string ink = "GlassInk", FontWeight? weight = null) => new TextBlock
    {
        Text = text, FontFamily = Widgets.Sans, FontSize = size, FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
    }.Paint(TextBlock.ForegroundProperty, ink);

    public static void Fade(UIElement e, double to, int milliseconds, int delay, bool animate)
    {
        if (!animate)
        {
            e.BeginAnimation(UIElement.OpacityProperty, null);
            e.Opacity = to;
            return;
        }
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(milliseconds)) { BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = Ease });
    }

    /// <summary>Tells the language to a window or menu, so that Windows takes the letters its font lacks from the right one: Chinese and Japanese draw them differently.</summary>
    public static T Speaking<T>(this T element) where T : FrameworkElement
    {
        element.Language = System.Windows.Markup.XmlLanguage.GetLanguage(L.Culture.Name);
        return element;
    }

    public static ContextMenu Menu() => new ContextMenu().Speaking();

    public static MenuItem Item(this ItemsControl menu, string text, Action? click = null, bool enabled = true, bool ticked = false, string? sign = null)
    {
        // An underscore in a file name is not a keyboard shortcut.
        var item = new MenuItem { Header = text.Replace("_", "__"), IsEnabled = enabled, IsChecked = ticked };
        if (sign is not null)
        {
            var drawing = Icon(sign, 20, 1.4);
            drawing.Margin = new Thickness(0, 0, 10, 0);
            item.Header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6), Children = { drawing, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
        }
        if (click is not null) item.Click += (_, _) => click();
        menu.Items.Add(item);
        return item;
    }

    public static void Line(this ItemsControl menu) => menu.Items.Add(new Separator());

    /// <summary>Opens a menu that closes when the user clicks anywhere else, even though the bars never take the focus.</summary>
    public static void Pop(this ContextMenu menu, UIElement at)
    {
        menu.PlacementTarget = at;
        Desk.Current?.Track(menu);
        menu.IsOpen = true;
    }
}

/// <summary>A window of glass with a title: personalising, choosing a cover, asking for a name.</summary>
public abstract class GlassDialog : Window
{
    private const double Pad = 48;
    private readonly Glass _glass = new();
    private readonly Desk _desk;
    private readonly double _width, _height;
    private int _dress;
    /// <summary>The monitor it opens on: that of the pointer.</summary>
    protected Display Home { get; }
    protected double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;
    protected Rect Area => Home.Area(Dpi);
    protected Grid Body { get; } = new() { Margin = new Thickness(0, 14, 0, 0) };

    protected GlassDialog(Desk desk, string title, double width, double height)
    {
        _desk = desk;
        this.Speaking();
        (WindowStyle, AllowsTransparency, Background, ResizeMode, ShowInTaskbar, UseLayoutRounding) = (WindowStyle.None, true, null, ResizeMode.NoResize, false, true);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Home = Displays.At(Native.Cursor());
        // On its monitor before it is measured, which may have another scale.
        if (!Home.Primary) Native.SetWindowPos(new WindowInteropHelper(this).EnsureHandle(), 0, Home.Work.X + 40, Home.Work.Y + 40, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        var area = Area;
        (_width, _height) = (width, Math.Min(height, area.Height - 40));
        (Width, Height, Title) = (_width + 2 * Pad, _height + 2 * Pad, title);
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
        Ui.Tone(Resources, light: false);
        Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Ui.Look("ThinScroll");

        var close = Ui.IconPress(Ui.CloseIcon, L.T("Cerrar"), Close);
        close.Paint(BackgroundProperty, "GlassFill");
        DockPanel.SetDock(close, Dock.Right);
        var heading = Ui.Words(title, 22, weight: FontWeights.Medium);
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.TextWrapping = TextWrapping.NoWrap;
        var header = new DockPanel { Background = Brushes.Transparent, Children = { close, heading } };
        DockPanel.SetDock(header, Dock.Top);
        // Moved by hand and not by Windows, which may be set to show only an outline while a window is dragged.
        Point grabbed = default, place = default;
        header.MouseLeftButtonDown += (_, _) =>
        {
            var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            (grabbed, place) = (Native.Cursor(), new Point(Left * dpi, Top * dpi));
            header.CaptureMouse();
        };
        header.MouseMove += (_, _) =>
        {
            if (!header.IsMouseCaptured) return;
            var to = place + (Native.Cursor() - grabbed);
            Native.SetWindowPos(new WindowInteropHelper(this).Handle, 0, (int)Math.Round(to.X), (int)Math.Round(to.Y), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
        };
        header.MouseLeftButtonUp += (_, _) => header.ReleaseMouseCapture();
        header.LostMouseCapture += (_, _) => _ = DressAsync();
        var content = new DockPanel { Margin = new Thickness(26, 22, 26, 22), Children = { header, Body } };
        Content = new Grid { Children = { _glass, new Grid { Margin = new Thickness(Pad), Background = Ui.Brush(Color.FromArgb(1, 0, 0, 0)), Children = { content } } } };
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        Activated += (_, _) => Lead(true);
        Deactivated += (_, _) => Lead(false);
        desk.Hub.SettingsChanged += Restyle;
        desk.WallpaperChanged += Restyle;
        Closed += (_, _) => { desk.Raise(_handle, false); desk.Hub.SettingsChanged -= Restyle; desk.WallpaperChanged -= Restyle; desk.TidySoon(); };
    }

    private nint _handle;

    /// <summary>In front of the bars, also of those that are always on top, while it is the one in use.</summary>
    private void Lead(bool yes)
    {
        // On its way out it no longer has a handle, but the bars remember the one it had.
        if (new WindowInteropHelper(this).Handle is var own && own != 0) (_handle, Topmost) = (own, yes);
        _desk.Raise(_handle, yes);
    }

    private void Restyle() => _ = DressAsync();

    /// <summary>Shows the window once its glass is ready, so it never flashes empty.</summary>
    public async void Present()
    {
        await DressAsync();
        Show();
        Lead(true);
        Activate();
        Native.SetForegroundWindow(_handle);
        if (!_desk.Hub.Settings.Animations) return;
        Opacity = 0;
        Ui.Fade(this, 1, 220, 0, true);
    }

    private async Task DressAsync()
    {
        var stamp = ++_dress;
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (stamp != _dress) return;
        await DressAsync(_glass, _desk.Hub.Settings.Glass, new Rect(Left, Top, Width, Height), Pad, () => stamp == _dress);
    }

    /// <summary>Makes a pane of the user's glass for a window, calmer than the bars, as long texts and controls need.</summary>
    /// <param name="window">Its place on the screen, with a margin of <paramref name="pad"/> around the pane.</param>
    /// <param name="wanted">False once something newer is on its way.</param>
    internal static async Task DressAsync(Glass glass, GlassConfig look, Rect window, double pad, Func<bool> wanted)
    {
        var calm = new GlassConfig { Blur = Math.Max(30, look.Blur), Refraction = look.Refraction, Tint = Math.Max(58, look.Tint), Rim = look.Rim, Round = look.Round, Prism = look.Prism, Shadow = Math.Max(40, look.Shadow), Bright = 0 };
        var dpi = VisualTreeHelper.GetDpi(glass).DpiScaleX;
        var shot = await Desk.ShootAsync(window, dpi);
        var image = await Task.Run(() => shot.Blurred(calm.Blur));
        if (!wanted()) return;
        glass.Dress(image, Desk.LightAt(shot, window.Left, window.Top, dpi), shot.LightColor, Desk.TintColor(look, shot, light: false), calm);
        glass.Move(Blob.From(new Rect(pad, pad, window.Width - 2 * pad, window.Height - 2 * pad), 34 * look.Round / 100), default, animate: false);
    }

    protected static ScrollViewer Scroller(UIElement content) => new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content, Margin = new Thickness(0, 0, -14, 0), Padding = new Thickness(0, 0, 14, 0), Focusable = false,
    };
}

/// <summary>Asks for one line of text, or for a yes.</summary>
public sealed class Ask : GlassDialog
{
    private Ask(Desk desk, string title, string text, string ok, string? value, Action<string> done) : base(desk, title, 420, value is null ? 210 : 226)
    {
        var words = Ui.Words(text, 15, "GlassSoft");
        words.Margin = new Thickness(0, 0, 0, 10);
        var box = new TextBox { Text = value ?? "", Style = Ui.Look("GlassBox"), Visibility = value is null ? Visibility.Collapsed : Visibility.Visible };
        AutomationProperties.SetName(box, text);
        void Finish()
        {
            if (value is not null && string.IsNullOrWhiteSpace(box.Text)) { box.Focus(); return; }
            Close();
            done(box.Text.Trim());
        }
        var accept = Ui.Press(ok, ok, Finish);
        accept.Paint(BackgroundProperty, "GlassInk").Paint(ForegroundProperty, "GlassOnInk");
        (accept.Height, accept.Padding, accept.IsDefault) = (42, new Thickness(22, 0, 22, 0), true);
        var cancel = Ui.Press(L.T("Cancelar"), L.T("Cancelar"), Close);
        (cancel.Height, cancel.Padding, cancel.Margin) = (42, new Thickness(18, 0, 18, 0), new Thickness(0, 0, 6, 0));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Children = { cancel, accept } };
        Body.Children.Add(new StackPanel { Children = { words, box } });
        Body.Children.Add(actions);
        ContentRendered += (_, _) => { if (value is null) accept.Focus(); else { box.Focus(); box.SelectAll(); } };
    }

    public static void Text(Desk desk, string title, string label, string value, string ok, Action<string> done) => new Ask(desk, title, label, ok, value, done).Present();
    public static void Confirm(Desk desk, string title, string text, string ok, Action done) => new Ask(desk, title, text, ok, null, _ => done()).Present();
}
