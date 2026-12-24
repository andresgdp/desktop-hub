using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// A small card of recent games that sits on the wallpaper, below every other window, and stays there
/// when Windows shows the desktop. It grows under the pointer to offer the details of each game.
/// </summary>
public partial class StripWindow : Window
{
    private const int HotkeyId = 1;
    private const uint EventForeground = 3;
    private const int MaxGames = 8;
    private const double EdgeMargin = 16, MiniPadding = 9, Corner = 14;
    private static readonly QuinticEase Ease = new() { EasingMode = EasingMode.EaseOut };
    private readonly RectangleGeometry _clip = new() { RadiusX = Corner, RadiusY = Corner };
    private readonly RectangleGeometry _outline = new() { RadiusX = Corner, RadiusY = Corner };
    private readonly DispatcherTimer _hover = new();
    private Size _miniSize;
    private int _capacity = MaxGames;
    private bool _open;
    private int _wheel;
    private readonly Hub _hub;
    private readonly Native.WinEventProc _onForeground;
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private nint _handle, _hook;
    private bool _raised, _ordering;
    private HwndSource _marker = null!;
    private string? _shownArt;

    public event Action<string?>? OpenRequested;

    public StripWindow(Hub hub)
    {
        _hub = hub;
        InitializeComponent();
        _onForeground = (_, _, _, _, _, _, _) => FollowDesktop();
        // Windows does not always announce "show desktop", so also look now and then.
        _settle.Tick += (_, _) => FollowDesktop();
        Rail.SelectionChanged += g => _ = ShowAsync(g);
        Rail.Activated += g => OpenRequested?.Invoke(g.Id);
        Rail.Scrolled += () =>
        {
            Back.Visibility = Rail.CanScrollBack ? Visibility.Visible : Visibility.Collapsed;
            Forward.Visibility = Rail.CanScrollForward ? Visibility.Visible : Visibility.Collapsed;
        };
        Card.PreviewMouseWheel += (_, e) => { OnWheel(-e.Delta); e.Handled = true; };
        hub.GamesChanged += Refresh;
        hub.RunningChanged += () => _ = ShowAsync(Rail.Selected);
        hub.SettingsChanged += ApplySettings;
        hub.Notified += message => Detail.Text = message;
        ContextMenu = BuildMenu();
        Card.Clip = _clip;
        Outline.Data = _outline;
        Card.MouseEnter += (_, _) => FollowPointer();
        Card.MouseLeave += (_, _) => FollowPointer();
        ContextMenu.Closed += (_, _) => FollowPointer();
        _hover.Tick += (_, _) =>
        {
            _hover.Stop();
            _open = Card.IsMouseOver || ContextMenu.IsOpen;
            Shape(animate: true);
            // At rest the card shows the first games, so it also opens there.
            if (!_open) Rail.Scroll(-Rail.Count);
        };
    }

    /// <summary>Creates the native window (which owns the shortcut) and shows the band if it is enabled.</summary>
    public void Prepare()
    {
        _handle = new WindowInteropHelper(this).EnsureHandle();
        var style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE, style | (nint)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
        HwndSource.FromHwnd(_handle)!.AddHook(OnMessage);
        HotkeyWorks = Native.RegisterHotKey(_handle, HotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, 'G');
        _hook = Native.SetWinEventHook(EventForeground, EventForeground, 0, _onForeground, 0, 0, 0);
        _marker = new HwndSource(new HwndSourceParameters("DesktopGameHub.Marker", 0, 0) { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = (int)Native.WS_EX_TOOLWINDOW });
        Native.SetWindowPos(_marker.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        _settle.Start();
        ApplySettings();
    }

    public static bool HotkeyWorks { get; private set; }

    private void ApplySettings()
    {
        var area = SystemParameters.WorkArea;
        var bottom = _hub.Settings.StripEdge == StripEdge.Bottom;
        var height = _hub.Settings.StripHeight;
        Rail.Animations = _hub.Settings.Animations;
        Rail.TileHeight = height - 28;

        // Fixed parts: side margins, text column and button; then one large cover and the small ones.
        var tile = Rail.TileHeight * 2 / 3;
        _capacity = Math.Clamp((int)((area.Width - 2 * EdgeMargin - 338 - tile) / (tile * Rail.RestScale + 10)) + 1, 1, MaxGames);
        Width = 338 + tile + (_capacity - 1) * (tile * Rail.RestScale + 10) + 8;
        Height = height;
        Left = area.Left + (area.Width - Width) / 2;
        Top = bottom ? area.Bottom - height - EdgeMargin : area.Top + EdgeMargin;
        Mini.VerticalAlignment = bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;

        if (_hub.Settings.StripVisible)
        {
            Show();
            Order(_raised ? Native.HWND_TOPMOST : Native.HWND_BOTTOM);
        }
        else Hide();
        Refresh();
    }

    private void Refresh()
    {
        var games = Library.Query(_hub.Games, new LibraryFilter(), SortMode.Recent)
            .OrderByDescending(g => g.Favorite).ToList();
        Rail.SetGames(games, Rail.Selected?.Id);
        BuildMini(games.Take(_capacity).ToList());
        Shape(animate: false);
    }

    private void BuildMini(List<HubGame> games)
    {
        var height = Math.Round(_hub.Settings.StripHeight * 0.26);
        Mini.Children.Clear();
        Mini.Margin = new Thickness(0, MiniPadding, 0, MiniPadding);
        Mini.Height = height;
        foreach (var game in games)
        {
            var cover = new Border
            {
                Width = Math.Round(height * 2 / 3), Height = height, CornerRadius = new CornerRadius(4),
                Margin = new Thickness(3, 0, 3, 0), Background = (Brush)FindResource("Field"),
            };
            Mini.Children.Add(cover);
            _ = FillMiniAsync(cover, game);
        }
        if (games.Count == 0)
            Mini.Children.Add(new TextBlock { Text = "Juegos", FontSize = 15, Foreground = (Brush)FindResource("Ink"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) });
        Mini.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _miniSize = new Size(Mini.DesiredSize.Width + 2 * MiniPadding - 6, height + 2 * MiniPadding);
    }

    private static async Task FillMiniAsync(Border cover, HubGame game)
    {
        // Twice the size on screen keeps such small pictures crisp.
        if (await Images.LoadAsync(game.Artwork.Cover, (int)cover.Width * 2) is { } image)
        {
            var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            cover.Background = brush;
            return;
        }
        var accent = await Images.AccentAsync(game.Artwork);
        cover.Background = Frozen(Images.Mix(Color.FromRgb(0x10, 0x14, 0x1E), accent, 0.35));
        if (await Images.LoadAsync(game.Artwork.IconSource, 256) is not { } icon) return;
        var picture = new Image { Source = icon, Width = cover.Width * 0.66 };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        cover.Child = picture;
    }

    /// <summary>Opens or closes the card by moving its rounded outline.</summary>
    private void Shape(bool animate)
    {
        var bottom = _hub.Settings.StripEdge == StripEdge.Bottom;
        var size = _open ? new Size(Width, Height) : _miniSize;
        var rect = new Rect((Width - size.Width) / 2 + 0.5, (bottom ? Height - size.Height : 0) + 0.5, size.Width - 1, size.Height - 1);
        animate &= _hub.Settings.Animations;
        var time = TimeSpan.FromMilliseconds(_open ? 300 : 240);

        foreach (var shape in new[] { _clip, _outline })
        {
            if (animate) shape.BeginAnimation(RectangleGeometry.RectProperty, new RectAnimation(rect, time) { EasingFunction = Ease });
            else
            {
                shape.BeginAnimation(RectangleGeometry.RectProperty, null);
                shape.Rect = rect;
            }
        }
        Full.IsHitTestVisible = _open;
        Fade(Full, _open ? 1 : 0, animate);
        Fade(Mini, _open ? 0 : 1, animate);
    }

    private static void Fade(UIElement element, double to, bool animate)
    {
        element.BeginAnimation(OpacityProperty, animate ? new DoubleAnimation(to, TimeSpan.FromMilliseconds(200)) : null);
        if (!animate) element.Opacity = to;
    }

    /// <summary>Waits a moment before reacting, so that crossing the card on the way elsewhere does nothing.</summary>
    private void FollowPointer()
    {
        _hover.Stop();
        var open = Card.IsMouseOver || ContextMenu.IsOpen;
        if (open == _open) return;
        _hover.Interval = TimeSpan.FromMilliseconds(open ? 90 : 320);
        _hover.Start();
    }

    private async Task ShowAsync(HubGame? game)
    {
        if (game is null)
        {
            GameTitle.Text = "Aún no hay juegos";
            Detail.Text = "Abre la biblioteca para añadirlos";
            Play.Visibility = Visibility.Collapsed;
            return;
        }
        game = _hub.Find(game.Id) ?? game;
        var running = _hub.IsRunning(game.Id);
        GameTitle.Text = game.Title;
        var state = Text.State(game, running);
        Detail.Text = state.Length > 0 ? state : game.LastPlayed is null ? Text.Platform(game.Platform) : Text.Last(game.LastPlayed);
        Play.Content = Text.Action(game, running);
        Play.IsEnabled = !running;
        Play.Visibility = Visibility.Visible;

        var accent = await AccentFor(_hub, game);
        if (Rail.Selected?.Id != game.Id) return;
        Paint(Resources, accent);
        var art = game.Artwork.HeroBlur ?? game.Artwork.Cover;
        if (art == _shownArt) return;
        var image = await Images.LoadAsync(art, 40);
        if (Rail.Selected?.Id != game.Id) return;
        _shownArt = art;
        Backdrop.Source = image;
    }

    public static Task<Color> AccentFor(Hub hub, HubGame game) =>
        hub.Settings.FixedAccent is { } hex && ColorConverter.ConvertFromString(hex) is Color fixedColor
            ? Task.FromResult(fixedColor)
            : Images.AccentAsync(game.Artwork);

    public static void Paint(ResourceDictionary resources, Color accent)
    {
        var ink = Color.FromRgb(0x10, 0x14, 0x1E);
        resources["Accent"] = Frozen(accent);
        resources["OnAccent"] = Frozen(Images.Luminance(accent) > 0.22 ? Images.Mix(ink, accent, 0.06) : Colors.White);
        resources["Base"] = Frozen(Images.Mix(ink, accent, 0.07));
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    private void OnPlay(object sender, RoutedEventArgs e)
    {
        if (_hub.Find(Rail.Selected?.Id) is not { } game) return;
        if (game.State == InstallState.Broken) OpenRequested?.Invoke(game.Id);
        else _hub.Launch(game);
    }

    private void OnBack(object sender, RoutedEventArgs e) => Rail.Scroll(1 - _capacity);

    private void OnForward(object sender, RoutedEventArgs e) => Rail.Scroll(_capacity - 1);

    /// <summary>Two games per wheel notch; touchpads send smaller amounts that add up.</summary>
    private void OnWheel(int delta)
    {
        if (Math.Sign(delta) != Math.Sign(_wheel)) _wheel = 0;
        _wheel += delta;
        var games = _wheel / 60;
        _wheel -= games * 60;
        if (games != 0) Rail.Scroll(games);
    }

    private void OnOpen(object sender, RoutedEventArgs e) => OpenRequested?.Invoke(null);

    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        void Add(string text, Action action)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("Abrir la biblioteca", () => OpenRequested?.Invoke(null));
        Add("Volver a detectar juegos", () => _ = _hub.RescanAsync());
        menu.Items.Add(new Separator());
        Add("Cerrar Desktop Game Hub", () => Application.Current.Shutdown());
        return menu;
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case Native.WM_HOTKEY when wParam == HotkeyId:
                OpenRequested?.Invoke(null);
                handled = true;
                break;
            case Native.WM_MOUSEACTIVATE:
                handled = true;
                return Native.MA_NOACTIVATE;
            case Native.WM_MOUSEHWHEEL when Card.IsMouseOver:
                OnWheel((short)(wParam >> 16));
                handled = true;
                break;
            case Native.WM_WINDOWPOSCHANGING when !_ordering:
                // Nothing but this class may move the band up in the stack.
                var pos = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.WINDOWPOS>(lParam);
                pos.flags |= Native.SWP_NOZORDER;
                System.Runtime.InteropServices.Marshal.StructureToPtr(pos, lParam, false);
                break;
            case Native.WM_DISPLAYCHANGE:
            case Native.WM_SETTINGCHANGE:
                Dispatcher.BeginInvoke(DispatcherPriority.Background, ApplySettings);
                break;
        }
        return 0;
    }

    /// <summary>
    /// "Show desktop" lifts the desktop over all windows. A hidden marker window that always stays at
    /// the bottom tells when that happens, even while the band itself is raised.
    /// </summary>
    private void FollowDesktop()
    {
        if (!IsVisible) return;
        var showingDesktop = Native.DesktopCovers(_marker.Handle);
        if (showingDesktop == _raised) return;
        _raised = showingDesktop;
        Order(showingDesktop ? Native.HWND_TOPMOST : Native.HWND_BOTTOM);
    }

    private void Order(nint after)
    {
        _ordering = true;
        Native.SetWindowPos(_handle, after, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        _ordering = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        Native.UnregisterHotKey(_handle, HotkeyId);
        Native.UnhookWinEvent(_hook);
        _settle.Stop();
        _marker.Dispose();
        base.OnClosed(e);
    }
}
