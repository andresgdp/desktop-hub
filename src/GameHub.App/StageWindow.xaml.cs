using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GameHub.Core;

namespace GameHub.App;

/// <summary>The expanded library. Rises from the edge where the strip lives and closes when it loses focus.</summary>
public partial class StageWindow : Window
{
    private static readonly QuinticEase Ease = new() { EasingMode = EasingMode.EaseOut };
    private readonly Hub _hub;
    private readonly Gamepad _pad = new();
    private readonly TranslateTransform _parallax = new();
    private LibraryFilter _filter = new();
    private string? _selectedId;
    private Image _front, _back;
    private string? _heroPath;
    private int _request;
    private bool _closing;

    public StageWindow(Hub hub, string? gameId)
    {
        _hub = hub;
        _selectedId = gameId;
        InitializeComponent();
        this.Speaking();
        (_front, _back) = (HeroA, HeroB);
        // Slightly larger than the window, so parallax never uncovers an edge.
        Scene.RenderTransformOrigin = new Point(0.5, 0.5);
        Scene.RenderTransform = new TransformGroup { Children = { new ScaleTransform(1.03, 1.03), _parallax } };
        Rail.SelectionChanged += g => _ = ShowAsync(g);
        Rail.Activated += _ => PlaySelected();
        _pad.Pressed += OnPad;
        hub.GamesChanged += OnGamesChanged;
        hub.RunningChanged += OnRunningChanged;
        hub.SettingsChanged += OnSettingsChanged;
        hub.Notified += ShowMessage;
        PreviewKeyDown += OnKey;
        MouseWheel += (_, e) => { if (!DrawerOpen) Rail.Step(e.Delta < 0 ? 1 : -1); };
        MouseMove += OnParallax;
        Deactivated += (_, _) => { if (!DialogOpen) Dismiss(); };
    }

    /// <summary>Set while a Windows file dialog is on top, so that losing focus to it does not close the stage.</summary>
    public bool DialogOpen { get; set; }
    private bool DrawerOpen => DrawerLayer.Visibility == Visibility.Visible;
    private HubGame? Current => _hub.Find(_selectedId);

    public void Present()
    {
        var area = SystemParameters.WorkArea;
        Width = area.Width;
        Height = _hub.Settings.StageSize == StageSize.FullArea ? area.Height : Math.Min(area.Height, Math.Max(640, area.Width * 0.37));
        Left = area.Left;
        var bottom = _hub.Settings.StripEdge == StripEdge.Bottom;
        var rest = bottom ? area.Bottom - Height : area.Top;
        Rail.TileHeight = Math.Clamp(Height * 0.33, 220, 420);
        RailRow.Height = new GridLength(Rail.TileHeight);
        Rail.Animations = _hub.Settings.Animations;
        Refresh();

        Top = _hub.Settings.Animations ? bottom ? area.Bottom - 1 : area.Top - Height + 1 : rest;
        Show();
        Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Rail.Focusable = true;
        Rail.FocusVisualStyle = null;
        Keyboard.Focus(Rail);
        if (_hub.Settings.Animations) Slide(Top, rest, 320, null);
    }

    public void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        _pad.Dispose();
        if (!_hub.Settings.Animations) { Close(); return; }
        var area = SystemParameters.WorkArea;
        Slide(Top, _hub.Settings.StripEdge == StripEdge.Bottom ? area.Bottom : area.Top - Height, 200, Close);
    }

    /// <summary>Moves the finished window. Windows composes it, so the contents are not drawn again.</summary>
    private void Slide(double from, double to, int milliseconds, Action? done)
    {
        var handle = new WindowInteropHelper(this).Handle;
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleY;
        var left = (int)Math.Round(Left * VisualTreeHelper.GetDpi(this).DpiScaleX);
        var clock = Stopwatch.StartNew();
        void Frame(object? s, EventArgs e)
        {
            var t = Math.Min(1, clock.Elapsed.TotalMilliseconds / milliseconds);
            var y = from + (to - from) * (1 - Math.Pow(1 - t, 4));
            Native.SetWindowPos(handle, 0, left, (int)Math.Round(y * dpi), 0, 0, Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            if (t < 1) return;
            CompositionTarget.Rendering -= Frame;
            done?.Invoke();
        }
        CompositionTarget.Rendering += Frame;
    }

    protected override void OnClosed(EventArgs e)
    {
        _pad.Dispose();
        _hub.GamesChanged -= OnGamesChanged;
        _hub.RunningChanged -= OnRunningChanged;
        _hub.SettingsChanged -= OnSettingsChanged;
        _hub.Notified -= ShowMessage;
        base.OnClosed(e);
    }

    public void Select(string gameId)
    {
        _filter = new LibraryFilter();
        _selectedId = gameId;
        Refresh();
    }

    private void OnGamesChanged() => Refresh();
    private void OnRunningChanged() => _ = ShowAsync(Current);
    private void OnSettingsChanged()
    {
        Rail.Animations = _hub.Settings.Animations;
        Refresh();
    }

    private void Refresh()
    {
        BuildTabs();
        var games = Library.Query(_hub.Games, _filter, _hub.Settings.Sort);
        var empty = games.Count == 0;
        Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        Info.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
        if (empty)
        {
            EmptyText.Text = _filter.Search.Length > 0 ? L.F($"Ningún juego coincide con «{_filter.Search}»")
                : _filter.FavoritesOnly ? L.T("Marca un juego con la estrella para verlo aquí") : L.T("No hay juegos en esta vista");
        }
        Rail.SetGames(games, _selectedId);
    }

    private void BuildTabs()
    {
        var visible = _hub.Games.Where(g => !g.Hidden).ToList();
        var tabs = new List<(string Name, LibraryFilter Filter)>
        {
            (L.T("Todos"), new()),
            (L.T("Favoritos"), new(FavoritesOnly: true)),
        };
        tabs.AddRange(visible.Where(g => !g.IsUtility).Select(g => g.Platform).Distinct().Order()
            .Select(p => (Text.Platform(p), new LibraryFilter(Platform: p))));
        if (visible.Any(g => g.IsUtility)) tabs.Add((L.T("Utilidades"), new(Utilities: true)));
        if (_hub.Games.Any(g => g.Hidden)) tabs.Add((L.T("Ocultos"), new(Hidden: true)));

        if (Tabs.Children.Count == tabs.Count && Tabs.Children.Cast<RadioButton>().Select(b => (string)b.Content).SequenceEqual(tabs.Select(t => t.Name)))
        {
            foreach (RadioButton b in Tabs.Children) b.IsChecked = (LibraryFilter)b.Tag == _filter with { Search = "" };
            return;
        }
        Tabs.Children.Clear();
        foreach (var (name, filter) in tabs)
        {
            var tab = new RadioButton
            {
                Content = name, Tag = filter, GroupName = "Tabs",
                Style = (Style)FindResource("Tab"),
                IsChecked = filter == _filter with { Search = "" },
            };
            tab.Click += (_, _) => Apply(filter with { Search = _filter.Search });
            Tabs.Children.Add(tab);
        }
    }

    private void Apply(LibraryFilter filter)
    {
        _filter = filter;
        Refresh();
    }

    private void StepTab(int by)
    {
        var tabs = Tabs.Children.Cast<RadioButton>().ToList();
        var next = tabs.FindIndex(t => t.IsChecked == true) + by;
        if (next >= 0 && next < tabs.Count) Apply((LibraryFilter)tabs[next].Tag with { Search = _filter.Search });
    }

    private async Task ShowAsync(HubGame? game)
    {
        if (game is null) return;
        var changed = _selectedId != game.Id;
        _selectedId = game.Id;
        var request = ++_request;
        var running = _hub.IsRunning(game.Id);
        if (changed) Message.Visibility = Visibility.Collapsed;

        Play.Content = Text.Action(game, running);
        Play.IsEnabled = !running;
        Favorite.Content = game.Favorite ? "\uE735" : "\uE734";
        AutomationProperties.SetName(Favorite, game.Favorite ? L.T("Quitar de favoritos") : L.T("Añadir a favoritos"));
        Favorite.ToolTip = AutomationProperties.GetName(Favorite);
        Facts.Children.Clear();
        AddFact(Text.Platform(game.Platform));
        AddFact(Text.Played(game.Minutes));
        AddFact(Text.Last(game.LastPlayed));
        AddFact(Text.State(game, running), strong: true);
        AutomationProperties.SetName(Rail, game.Title);

        var hero = game.Artwork.Hero ?? game.Artwork.Cover;
        // A cover stretched across the stage only works as a soft wash of color.
        var width = game.Artwork.Hero is null ? 24 : (int)Math.Max(1920, ActualWidth * 0.75);
        var logoTask = Images.LogoAsync(game.Artwork.Logo);
        var accentTask = Accents.For(_hub, game);
        var heroTask = Images.LoadAsync(hero, width);
        await Task.WhenAll(logoTask, accentTask, heroTask);
        // Moving fast through the row leaves older requests behind.
        if (request != _request || _closing) return;

        Logo.Source = logoTask.Result;
        Logo.Visibility = logoTask.Result is null ? Visibility.Collapsed : Visibility.Visible;
        GameTitle.Text = game.Title;
        GameTitle.Visibility = logoTask.Result is null ? Visibility.Visible : Visibility.Collapsed;
        Accents.Paint(Resources, accentTask.Result);
        ShowHero(hero ?? game.Id, heroTask.Result, accentTask.Result);
    }

    private void AddFact(string text, bool strong = false)
    {
        if (text.Length == 0) return;
        var fact = new TextBlock { Text = text, FontSize = 17, Margin = new Thickness(0, 0, 30, 0) };
        fact.SetResourceReference(TextBlock.ForegroundProperty, strong ? "Accent" : "Ink");
        Facts.Children.Add(fact);
    }

    private void ShowHero(string key, ImageSource? image, Color accent)
    {
        if (key == _heroPath && _front.Source is not null) return;
        _heroPath = key;
        (_front, _back) = (_back, _front);
        _front.Source = image ?? Glow(accent);
        Panel.SetZIndex(_front, 1);
        Panel.SetZIndex(_back, 0);
        var old = _back;
        if (!_hub.Settings.Animations)
        {
            _front.BeginAnimation(OpacityProperty, null);
            _front.Opacity = 1;
            old.Source = null;
            return;
        }
        var front = _front;
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = Ease };
        fade.Completed += (_, _) => { if (front == _front) old.Source = null; };
        front.BeginAnimation(OpacityProperty, fade);
    }

    private static DrawingImage Glow(Color accent)
    {
        var ink = Color.FromRgb(0x10, 0x14, 0x1E);
        var brush = new RadialGradientBrush(Images.Mix(ink, accent, 0.6), Images.Mix(ink, accent, 0.08))
        {
            Center = new Point(0.74, 0.3), GradientOrigin = new Point(0.74, 0.3), RadiusX = 0.6, RadiusY = 0.9,
        };
        var image = new DrawingImage(new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(0, 0, 1920, 720))));
        image.Freeze();
        return image;
    }

    private void OnParallax(object sender, MouseEventArgs e)
    {
        if (!_hub.Settings.Animations || DrawerOpen) return;
        var p = e.GetPosition(this);
        var to = TimeSpan.FromMilliseconds(500);
        _parallax.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation((0.5 - p.X / ActualWidth) * 26, to) { EasingFunction = Ease });
        _parallax.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation((0.5 - p.Y / ActualHeight) * 14, to) { EasingFunction = Ease });
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (DrawerOpen) CloseDrawer();
            else if (Search.Text.Length > 0) Search.Clear();
            else Dismiss();
            e.Handled = true;
            return;
        }
        if (DrawerOpen) return;
        var typing = Search.IsKeyboardFocused;
        var onRail = Rail.IsKeyboardFocused;
        switch (e.Key)
        {
            case Key.Left when onRail: Rail.Step(-1); break;
            case Key.Right when onRail: Rail.Step(1); break;
            case Key.Home when onRail: Rail.Select(0); break;
            case Key.Down when !onRail: Keyboard.Focus(Rail); break;
            case Key.Up when onRail: Keyboard.Focus(Play); break;
            case Key.Enter when onRail || typing: PlaySelected(); break;
            case Key.F when Keyboard.Modifiers == ModifierKeys.Control: Keyboard.Focus(Search); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        // Typing anywhere starts a search.
        if (!DrawerOpen && !Search.IsKeyboardFocused && e.Text.Length == 1 && char.IsLetterOrDigit(e.Text[0]))
        {
            Search.Text += e.Text;
            Search.CaretIndex = Search.Text.Length;
            Keyboard.Focus(Search);
            e.Handled = true;
        }
        base.OnPreviewTextInput(e);
    }

    private void OnPad(Pad pad)
    {
        if (!IsActive) return;
        if (DrawerOpen)
        {
            if (pad.HasFlag(Pad.B)) CloseDrawer();
            return;
        }
        if (pad.HasFlag(Pad.Left)) Rail.Step(-1);
        if (pad.HasFlag(Pad.Right)) Rail.Step(1);
        if (pad.HasFlag(Pad.LeftShoulder)) StepTab(-1);
        if (pad.HasFlag(Pad.RightShoulder)) StepTab(1);
        if (pad.HasFlag(Pad.Y)) ToggleFavorite();
        if (pad.HasFlag(Pad.A)) PlaySelected();
        if (pad.HasFlag(Pad.B)) Dismiss();
    }

    private void PlaySelected()
    {
        if (Rail.Selected is null || Current is not { } game) return;
        if (game.State == InstallState.Broken) OpenDrawer(new EditPanel(_hub, this, game));
        else _hub.Launch(game);
    }

    private void ToggleFavorite()
    {
        if (Current is { } game) _hub.Edit(game.Id, o => o.Favorite = !o.Favorite);
    }

    private void ShowMessage(string text)
    {
        Message.Text = text;
        Message.Visibility = Visibility.Visible;
    }

    private void OpenDrawer(UIElement content)
    {
        DrawerContent.Content = content;
        DrawerLayer.Visibility = Visibility.Visible;
        if (_hub.Settings.Animations)
            DrawerMove.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(480, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = Ease });
        content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    public void CloseDrawer()
    {
        DrawerLayer.Visibility = Visibility.Collapsed;
        DrawerContent.Content = null;
        Keyboard.Focus(Rail);
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Apply(_filter with { Search = Search.Text.Trim() });
    }

    private void OnShowAll(object sender, RoutedEventArgs e)
    {
        _filter = new LibraryFilter();
        Search.Clear();
        Refresh();
        Keyboard.Focus(Rail);
    }

    private void OnPlay(object sender, RoutedEventArgs e) => PlaySelected();
    private void OnFavorite(object sender, RoutedEventArgs e) => ToggleFavorite();
    private void OnEdit(object sender, RoutedEventArgs e) { if (Current is { } game) OpenDrawer(new EditPanel(_hub, this, game)); }
    private void OnAdd(object sender, RoutedEventArgs e) => OpenDrawer(new EditPanel(_hub, this, null));
    private void OnSettings(object sender, RoutedEventArgs e) => OpenDrawer(new SettingsPanel(_hub, this));
    private void OnDismiss(object sender, RoutedEventArgs e) => Dismiss();
    private void OnDrawerOutside(object sender, MouseButtonEventArgs e) => CloseDrawer();
}
