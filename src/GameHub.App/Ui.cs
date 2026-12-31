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
    protected Grid Body { get; } = new() { Margin = new Thickness(0, 14, 0, 0) };

    protected GlassDialog(Desk desk, string title, double width, double height)
    {
        _desk = desk;
        this.Speaking();
        var area = SystemParameters.WorkArea;
        (_width, _height) = (width, Math.Min(height, area.Height - 40));
        (Width, Height, Title) = (_width + 2 * Pad, _height + 2 * Pad, title);
        (WindowStyle, AllowsTransparency, Background, ResizeMode, ShowInTaskbar, UseLayoutRounding) = (WindowStyle.None, true, null, ResizeMode.NoResize, false, true);
        WindowStartupLocation = WindowStartupLocation.Manual;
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
