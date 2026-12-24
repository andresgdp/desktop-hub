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
    public const string CloseIcon = "M6,6 L18,18 M18,6 L6,18";
    public const string PlusIcon = "M12,5 V19 M5,12 H19";
    public const string CopyIcon = "M11,8 H17 A3,3 0 0 1 20,11 V17 A3,3 0 0 1 17,20 H11 A3,3 0 0 1 8,17 V11 A3,3 0 0 1 11,8 M4,15 V7 A3,3 0 0 1 7,4 H15";
    public const string GridIcon = "M5,5 H10 V10 H5 Z M14,5 H19 V10 H14 Z M5,14 H10 V19 H5 Z M14,14 H19 V19 H14 Z";
    public const string UpIcon = "M7,14 L12,9 L17,14";
    public const string DownIcon = "M7,10 L12,15 L17,10";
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

    public static ContextMenu Menu() => new();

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
    protected Grid Body { get; } = new() { Margin = new Thickness(0, 14, 0, 0) };

    protected GlassDialog(Desk desk, string title, double width, double height)
    {
        _desk = desk;
        var area = SystemParameters.WorkArea;
        (_width, _height) = (width, Math.Min(height, area.Height - 40));
        (Width, Height, Title) = (_width + 2 * Pad, _height + 2 * Pad, title);
        (WindowStyle, AllowsTransparency, Background, ResizeMode, ShowInTaskbar, UseLayoutRounding) = (WindowStyle.None, true, null, ResizeMode.NoResize, false, true);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
        Ui.Tone(Resources, light: false);
        Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Ui.Look("ThinScroll");

        var close = Ui.IconPress(Ui.CloseIcon, "Cerrar", Close);
        close.Paint(BackgroundProperty, "GlassFill");
        DockPanel.SetDock(close, Dock.Right);
        var heading = Ui.Words(title, 22, weight: FontWeights.Medium);
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.TextWrapping = TextWrapping.NoWrap;
        var header = new DockPanel { Background = Brushes.Transparent, Children = { close, heading } };
        DockPanel.SetDock(header, Dock.Top);
        header.MouseLeftButtonDown += (_, _) => { DragMove(); _ = DressAsync(); };
        var content = new DockPanel { Margin = new Thickness(26, 22, 26, 22), Children = { header, Body } };
        Content = new Grid { Children = { _glass, new Grid { Margin = new Thickness(Pad), Background = Ui.Brush(Color.FromArgb(1, 0, 0, 0)), Children = { content } } } };
        KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
        desk.Hub.SettingsChanged += Restyle;
        desk.WallpaperChanged += Restyle;
        Closed += (_, _) => { desk.Hub.SettingsChanged -= Restyle; desk.WallpaperChanged -= Restyle; desk.TidySoon(); };
    }

    private void Restyle() => _ = DressAsync();

    /// <summary>Shows the window once its glass is ready, so it never flashes empty.</summary>
    public async void Present()
    {
        await DressAsync();
        Show();
        Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        if (!_desk.Hub.Settings.Animations) return;
        Opacity = 0;
        Ui.Fade(this, 1, 220, 0, true);
    }

    private async Task DressAsync()
    {
        var stamp = ++_dress;
        await Dispatcher.Yield(DispatcherPriority.Background);
        if (stamp != _dress) return;
        var look = _desk.Hub.Settings.Glass;
        // Long texts and controls need a calmer pane than the bars.
        var calm = new GlassConfig { Blur = Math.Max(30, look.Blur), Refraction = look.Refraction, Tint = Math.Max(58, look.Tint), Rim = look.Rim, Round = look.Round, Prism = look.Prism, Shadow = Math.Max(40, look.Shadow), Bright = 0 };
        var shot = await Desk.ShootAsync(new Rect(Left, Top, Width, Height));
        var image = await Task.Run(() => shot.Blurred(calm.Blur));
        if (stamp != _dress) return;
        _glass.Dress(image, Desk.LightAt(shot, Left, Top), shot.LightColor, Desk.TintColor(look, shot, light: false), calm);
        _glass.Move(Blob.From(new Rect(Pad, Pad, _width, _height), 34 * look.Round / 100), default, animate: false);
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
        var cancel = Ui.Press("Cancelar", "Cancelar", Close);
        (cancel.Height, cancel.Padding, cancel.Margin) = (42, new Thickness(18, 0, 18, 0), new Thickness(0, 0, 6, 0));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Children = { cancel, accept } };
        Body.Children.Add(new StackPanel { Children = { words, box } });
        Body.Children.Add(actions);
        ContentRendered += (_, _) => { if (value is null) accept.Focus(); else { box.Focus(); box.SelectAll(); } };
    }

    public static void Text(Desk desk, string title, string label, string value, string ok, Action<string> done) => new Ask(desk, title, label, ok, value, done).Present();
    public static void Confirm(Desk desk, string title, string text, string ok, Action done) => new Ask(desk, title, text, ok, null, _ => done()).Present();
}
