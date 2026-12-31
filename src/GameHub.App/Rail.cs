using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A cover that shows its artwork, or its icon and title when the game has none.</summary>
public sealed class GameTile : Button
{
    private static readonly ControlTemplate Bare = new(typeof(Button))
    {
        VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)),
    };

    public readonly ScaleTransform Scale = new(1, 1);
    public readonly TranslateTransform Move = new();
    public readonly HubGame Game;

    public GameTile(HubGame game, double width, double height)
    {
        Game = game;
        Template = Bare;
        Focusable = false;
        Cursor = Cursors.Hand;
        Width = width;
        Height = height;
        RenderTransformOrigin = new Point(0, 1);
        RenderTransform = new TransformGroup { Children = { Scale, Move } };
        AutomationProperties.SetName(this, game.Title);
        Content = new Border { CornerRadius = new CornerRadius(width * 0.075), Background = Ui.Brush(Color.FromArgb(0x1F, 255, 255, 255)) };
        _ = LoadAsync(width, height);
    }

    private async Task LoadAsync(double width, double height)
    {
        var dim = Game.State is InstallState.Ready or InstallState.UpdatePending ? 1 : 0.6;
        var scale = (Application.Current.MainWindow is { } main ? PresentationSource.FromVisual(main) : null)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        if (await Images.LoadAsync(Game.Artwork.Cover, (int)(width * scale)) is { } cover)
        {
            var picture = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            Content = new Border { CornerRadius = new CornerRadius(width * 0.075), Background = Ui.Frozen(picture), Opacity = dim };
            return;
        }

        var icon = await Images.LoadAsync(Game.Artwork.IconSource, 256);
        var accent = await Images.AccentAsync(Game.Artwork);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(width * 0.09), Opacity = dim };
        if (icon is not null)
        {
            var image = new Image { Source = icon, Width = width * 0.5, Height = width * 0.5, Margin = new Thickness(0, 0, 0, height * 0.05) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            stack.Children.Add(image);
        }
        stack.Children.Add(new TextBlock
        {
            Text = Game.Title,
            FontFamily = Widgets.Sans,
            FontSize = width * 0.095,
            FontWeight = FontWeights.Medium,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = height * 0.36,
        });
        // As in the bars: a card of its own colour.
        var ink = Color.FromRgb(0x18, 0x1B, 0x22);
        Content = new Border
        {
            CornerRadius = new CornerRadius(width * 0.075),
            Background = new LinearGradientBrush(Images.Mix(ink, accent, 0.5), Images.Mix(ink, accent, 0.14), 90),
            Child = stack,
        };
    }
}

/// <summary>A horizontal row of covers where the selected one grows and the rest make room for it.</summary>
public sealed class Rail : Canvas
{
    private const double Gap = 10, SelectedGap = 18;
    private static readonly IEasingFunction Ease = Frozen(new QuinticEase { EasingMode = EasingMode.EaseOut });
    private readonly List<GameTile> _tiles = [];
    private string _signature = "";
    private int _first;
    private long _scrollingUntil;

    public Rail()
    {
        ClipToBounds = true;
        Background = Brushes.Transparent;
        SizeChanged += (_, _) => { Arrange(animate: false); Scrolled?.Invoke(); };
    }

    public double TileHeight { get; set; } = 300;
    public double RestScale { get; set; } = 0.72;
    public bool SelectOnHover { get; set; }
    public bool Animations { get; set; } = true;
    public int Count => _tiles.Count;
    public int SelectedIndex { get; private set; } = -1;
    public HubGame? Selected => SelectedIndex >= 0 && SelectedIndex < _tiles.Count ? _tiles[SelectedIndex].Game : null;

    public event Action<HubGame?>? SelectionChanged;
    /// <summary>The already selected cover was clicked, or any cover when hovering selects.</summary>
    public event Action<HubGame>? Activated;
    /// <summary>The visible part of a row that selects on hover may have changed.</summary>
    public event Action? Scrolled;

    public bool CanScrollBack => _first > 0;
    public bool CanScrollForward => _first < LastFirst;

    private double Full => TileHeight * 2 / 3;
    private double Pitch => Full * RestScale + Gap;
    private double MaxOffset => Math.Max(0, (_tiles.Count - 1) * Pitch + SelectedGap - Gap + Full - ActualWidth);
    private int LastFirst => ActualWidth == 0 ? 0 : (int)Math.Ceiling(MaxOffset / Pitch - 0.01);
    private double HoverOffset => Math.Min(_first * Pitch, MaxOffset);

    private static IEasingFunction Frozen(QuinticEase e) { e.Freeze(); return e; }

    public void SetGames(IReadOnlyList<HubGame> games, string? selectId)
    {
        var signature = TileHeight + "|" + string.Join("|", games.Select(g => $"{g.Id};{g.Title};{g.State};{g.Artwork}"));
        if (signature != _signature)
        {
            _signature = signature;
            Children.Clear();
            _tiles.Clear();
            var width = TileHeight * 2 / 3;
            foreach (var game in games)
            {
                var tile = new GameTile(game, width, TileHeight);
                var index = _tiles.Count;
                tile.Click += (_, _) =>
                {
                    if (SelectOnHover || SelectedIndex == index) { Select(index); Activated?.Invoke(game); }
                    else Select(index);
                };
                // Covers that slide past a still pointer while the row scrolls must not be selected.
                if (SelectOnHover) tile.MouseMove += (_, _) => { if (Environment.TickCount64 >= _scrollingUntil) Select(index); };
                _tiles.Add(tile);
                Children.Add(tile);
            }
        }
        SelectedIndex = games.Count == 0 ? -1 : Math.Max(0, games.ToList().FindIndex(g => g.Id == selectId));
        _first = Math.Clamp(_first, 0, LastFirst);
        Arrange(animate: false);
        Scrolled?.Invoke();
        // The details may have changed even when the covers did not.
        SelectionChanged?.Invoke(SelectedIndex < 0 ? null : games[SelectedIndex]);
    }

    /// <summary>Scrolls a row that selects on hover, and selects the cover that ends up under the pointer.</summary>
    public void Scroll(int by)
    {
        var first = Math.Clamp(_first + by, 0, LastFirst);
        if (first == _first || _tiles.Count == 0) return;
        _first = first;
        _scrollingUntil = Environment.TickCount64 + (Animations ? 300 : 0);
        var offset = HoverOffset;
        var low = (int)Math.Ceiling(offset / Pitch - 0.01);
        var high = Math.Max(low, (int)Math.Floor((offset + ActualWidth - Full - SelectedGap + Gap) / Pitch + 0.01));
        var wanted = IsMouseOver ? (int)((Mouse.GetPosition(this).X + offset) / Pitch) : SelectedIndex;
        var index = Math.Clamp(Math.Clamp(wanted, low, high), 0, _tiles.Count - 1);
        var changed = index != SelectedIndex;
        SelectedIndex = index;
        Arrange(animate: true);
        Scrolled?.Invoke();
        Sounds.Play(Cue.Tick, 0.9, by > 0 ? 1.04 : 0.95);
        if (changed) SelectionChanged?.Invoke(_tiles[index].Game);
    }

    public void Step(int by) => Select(Math.Clamp(SelectedIndex + by, 0, Math.Max(0, _tiles.Count - 1)));

    public void Select(int index)
    {
        if (index == SelectedIndex || index < 0 || index >= _tiles.Count) return;
        Sounds.Play(Cue.Tick, 0.8, index > SelectedIndex ? 1.04 : 0.95);
        SelectedIndex = index;
        Arrange(animate: true);
        SelectionChanged?.Invoke(_tiles[index].Game);
    }

    private void Arrange(bool animate)
    {
        if (_tiles.Count == 0 || ActualWidth == 0) return;
        double full = TileHeight * 2 / 3, rest = full * RestScale;
        var total = (_tiles.Count - 1) * (rest + Gap) + full + 2 * (SelectedGap - Gap);
        var center = SelectedIndex * (rest + Gap) + full / 2;
        // Hovering must not scroll the row, or the covers would slide away from under the pointer.
        var offset = SelectOnHover ? HoverOffset : Math.Clamp(center - ActualWidth * 0.42, 0, Math.Max(0, total - ActualWidth));

        var x = -offset;
        for (var i = 0; i < _tiles.Count; i++)
        {
            var selected = i == SelectedIndex;
            if (selected && i > 0) x += SelectedGap - Gap;
            Place(_tiles[i], x, selected ? 1 : RestScale, animate);
            SetTop(_tiles[i], Math.Max(0, ActualHeight - TileHeight));
            x += (selected ? full : rest) + (selected ? SelectedGap : Gap);
        }
    }

    private void Place(GameTile tile, double x, double scale, bool animate)
    {
        var offscreen = Math.Min(x, tile.Move.X) > ActualWidth || Math.Max(x, tile.Move.X) + tile.Width < 0;
        Set(tile.Move, TranslateTransform.XProperty, x, animate && !offscreen);
        Set(tile.Scale, ScaleTransform.ScaleXProperty, scale, animate && !offscreen);
        Set(tile.Scale, ScaleTransform.ScaleYProperty, scale, animate && !offscreen);
    }

    private void Set(Animatable target, DependencyProperty property, double value, bool animate)
    {
        if (animate && Animations)
        {
            target.BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(380)) { EasingFunction = Ease });
            return;
        }
        target.BeginAnimation(property, null);
        target.SetValue(property, value);
    }
}
