using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A sheet that grows downwards, with notes and keys to place anywhere and ink on top of them.</summary>
public sealed class BoardPage : BarPage
{
    private enum Tool { Move, Pen, Eraser }

    private const double Wide = 820, Bar_ = 51, Low = 440 - Bar_, CardLeast = BoardFit.Least, CardMost = BoardFit.Most;
    private static readonly (string Hex, string Name)[] Papers = [("#2C313B", "Del cristal"), ("#2B3A55", "Azul"), ("#1F4D46", "Verde"), ("#6B2E3C", "Vino"), ("#5A4A7D", "Violeta"), ("#6A5426", "Ocre")];
    private static readonly (string Hex, string Name)[] Inks = [("#FFFFFF", "Blanco"), ("#F2D16B", "Amarillo"), ("#F08A7B", "Coral"), ("#8FD3A8", "Verde"), ("#8DB8F5", "Azul")];
    // Kept while the hub is open, so the board comes back as it was left.
    private static Tool _tool;
    private static string _ink = Inks[0].Hex;
    private static bool _thick;

    private readonly BoardData _data;
    private readonly Canvas _cards = new();
    private readonly InkCanvas _drawing = new() { Background = Brushes.Transparent, Focusable = false };
    private readonly Grid _surface;
    private readonly ScrollViewer _view;
    private readonly StackPanel _tools = new() { Orientation = Orientation.Horizontal }, _pens = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _undoButton, _redoButton, _noteButton, _keyButton;
    private readonly TextBlock _empty;
    private readonly List<(Action Back, Action Forth)> _undo = [], _redo = [];
    private bool _undoing;
    // Written but not yet placed by hand: these may still be moved and widened to fit among the others.
    private readonly HashSet<BoardCard> _loose = [];
    // Shows what a card is in line with while it is moved.
    private readonly Border _lineX = new() { Width = 1, IsHitTestVisible = false, Visibility = Visibility.Hidden, HorizontalAlignment = HorizontalAlignment.Left, Opacity = 0.7 };
    private readonly Border _lineY = new() { Height = 1, IsHitTestVisible = false, Visibility = Visibility.Hidden, VerticalAlignment = VerticalAlignment.Top, Opacity = 0.7 };
    // Width of the sheet: that of the page, or more when something lies further to the right.
    private double _wide, _low = Low;

    public BoardPage(DockWindow bar, Hub hub, HubSection section) : base(bar, hub, section)
    {
        _data = hub.Notes.BoardFor(section.Id);
        if (_data.Ink is { Length: > 0 } ink)
        {
            try { using var stream = new MemoryStream(ink); _drawing.Strokes = new StrokeCollection(stream); }
            catch (ArgumentException) { }
        }
        _drawing.Strokes.StrokesChanged += OnStrokes;
        _drawing.EraserShape = new EllipseStylusShape(14, 14);

        _empty = Ui.Words(L.T("Guarda una nota o una clave, o dibuja lo que quieras."), 15, "GlassSoft");
        (_empty.HorizontalAlignment, _empty.VerticalAlignment, _empty.IsHitTestVisible) = (HorizontalAlignment.Center, VerticalAlignment.Center, false);
        _surface = new Grid { HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = true, Background = Brushes.Transparent, Children = { _empty, _cards, _lineX, _lineY, _drawing } };
        _lineX.Paint(BackgroundProperty, "GlassInk");
        _lineY.Paint(BackgroundProperty, "GlassInk");
        _view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _surface, Focusable = false };
        // The scroll bar lies over the sheet instead of making it narrower.
        _view.Style = Ui.Look("OverScroll");

        _undoButton = Ui.IconPress(Ui.UndoIcon, L.T("Deshacer"), Undo, 36, 20);
        _redoButton = Ui.IconPress(Ui.RedoIcon, L.T("Rehacer"), Redo, 36, 20);
        (_undoButton.ToolTip, _redoButton.ToolTip) = (L.T("Deshacer (Ctrl+Z)"), L.T("Rehacer (Ctrl+Mayús+Z)"));
        _noteButton = Named(Ui.NoteIcon, L.T("Nota"), L.T("Añadir nota"), () => AddCard(CardKind.Note));
        _keyButton = Named(Ui.KeyIcon, L.T("Clave"), L.T("Añadir clave"), () => AddCard(CardKind.Key));
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { _undoButton, _redoButton, _noteButton, _keyButton } };
        DockPanel.SetDock(right, Dock.Right);
        var head = new Border { Height = Bar_, Padding = new Thickness(10, 7, 10, 7), BorderThickness = new Thickness(0, 0, 0, 1), Child = new DockPanel { LastChildFill = false, Children = { right, _tools, _pens } } }.Paint(BorderBrushProperty, "GlassFill");
        DockPanel.SetDock(head, Dock.Top);
        Child = new DockPanel { Children = { head, _view } };

        Spread(Wide, Low);
        SizeChanged += (_, e) => { Spread(e.NewSize.Width, e.NewSize.Height - Bar_); Fit(); Refresh(); };
        foreach (var card in _data.Cards.ToList()) _cards.Children.Add(Card(card));
        PreviewKeyDown += (_, e) =>
        {
            var keys = Keyboard.Modifiers;
            var back = e.Key == Key.Z && keys == ModifierKeys.Control;
            var forth = e.Key == Key.Z && keys == (ModifierKeys.Control | ModifierKeys.Shift) || e.Key == Key.Y && keys == ModifierKeys.Control;
            if (!back && !forth) return;
            e.Handled = true;
            // Inside a box, its text goes first.
            if (Keyboard.FocusedElement is TextBox box && (back ? box.CanUndo : box.CanRedo)) { if (back) box.Undo(); else box.Redo(); }
            else if (back) Undo();
            else Redo();
        };
        // Drawing or moving a card is enough for the shortcuts to work, without having to write first.
        (Focusable, FocusVisualStyle) = (true, null);
        PreviewMouseLeftButtonDown += (_, e) => { if (BoxAt(e.OriginalSource) is null) { Bar.Hear(); Focus(); } };
        Use(_tool);
        Fit();
    }

    public override string Hint => _tool switch
    {
        Tool.Pen => L.T("Dibuja en cualquier parte, también sobre las notas"),
        Tool.Eraser => L.T("Pasa sobre un trazo para borrarlo"),
        _ => _data.Cards.Count > 0 ? L.T("Arrastra una tarjeta por su parte de arriba") : "",
    };

    // ---- Tools ----

    private static Button Named(string glyph, string text, string name, Action click)
    {
        var icon = Ui.Icon(glyph, 20);
        icon.Margin = new Thickness(0, 0, 7, 0);
        var button = Ui.Press(new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } }, name, click);
        (button.Height, button.Padding, button.Margin, button.FontSize) = (36, new Thickness(12, 0, 14, 0), new Thickness(6, 0, 0, 0), 14.5);
        Ui.SetRound(button, new CornerRadius(18));
        return button.Paint(BackgroundProperty, "GlassFill").Paint(Control.ForegroundProperty, "GlassInk");
    }

    private void Use(Tool tool)
    {
        _tool = tool;
        _tools.Children.Clear();
        foreach (var (kind, glyph, name) in new[] { (Tool.Move, Ui.PointerIcon, L.T("Mover y escribir")), (Tool.Pen, Ui.PenIcon, L.T("Dibujar")), (Tool.Eraser, Ui.EraserIcon, L.T("Borrar trazos")) })
        {
            var on = kind == tool;
            var button = Ui.IconPress(glyph, name, () => { Use(kind); Bar.Describe(); }, 36, 21);
            button.Margin = new Thickness(0, 0, 4, 0);
            AutomationProperties.SetItemStatus(button, on ? L.T("Seleccionada") : "");
            if (on) button.Paint(BackgroundProperty, "GlassInk").Paint(Control.ForegroundProperty, "GlassOnInk");
            _tools.Children.Add(button);
        }

        _pens.Children.Clear();
        if (tool == Tool.Pen)
        {
            foreach (var (hex, name) in Inks) _pens.Children.Add(Dot(hex, L.F($"Tinta: {L.T(name)}"), _ink == hex, () => { _ink = hex; Use(Tool.Pen); }));
            foreach (var (thick, name) in new[] { (false, L.T("Trazo fino")), (true, L.T("Trazo grueso")) })
            {
                var line = new Border { Width = 18, Height = thick ? 6 : 2.5, CornerRadius = new CornerRadius(3) }.Paint(BackgroundProperty, "GlassInk");
                var button = Ui.Press(line, name, () => { _thick = thick; Use(Tool.Pen); });
                (button.Width, button.Height, button.ToolTip, button.Margin) = (34, 36, name, new Thickness(thick ? 0 : 8, 0, 0, 0));
                AutomationProperties.SetItemStatus(button, _thick == thick ? L.T("Seleccionado") : "");
                if (_thick == thick) button.Paint(BackgroundProperty, "GlassFill2");
                _pens.Children.Add(button);
            }
        }

        // With the pointer, clicks go through the ink to the cards.
        _drawing.IsHitTestVisible = tool != Tool.Move;
        _drawing.EditingMode = tool switch { Tool.Pen => InkCanvasEditingMode.Ink, Tool.Eraser => InkCanvasEditingMode.EraseByStroke, _ => InkCanvasEditingMode.None };
        var width = _thick ? 6 : 2.4;
        _drawing.DefaultDrawingAttributes = new DrawingAttributes { Color = Of(_ink), Width = width, Height = width, FitToCurve = true };
        Refresh();
    }

    private static Color Of(string hex)
    {
        if (hex.Length == 0) hex = Papers[0].Hex;
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch (FormatException) { return Of(Papers[0].Hex); }
    }

    /// <summary>
    /// What a card is made of: the glass of the bar, a little lighter than the sheet, or a colour of its own.
    /// Barely see-through, or the letters of a card under it would show.
    /// </summary>
    private SolidColorBrush Paper(string hex)
    {
        var c = hex.Length == 0 || hex == Papers[0].Hex ? Images.Mix(Deep, Colors.White, 0.13) : Of(hex);
        return Ui.Brush(Color.FromArgb(0xE2, c.R, c.G, c.B));
    }

    protected override void Worn()
    {
        foreach (var made in _cards.Children.OfType<Border>()) made.Background = Paper(((BoardCard)made.Tag).Color);
    }

    private static Button Dot(string hex, string name, bool chosen, Action click)
    {
        var dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Ui.Brush(Of(hex)) };
        var ring = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Child = dot };
        if (chosen) ring.Paint(BorderBrushProperty, "GlassInk");
        var button = Ui.Press(ring, name, click, "TileButton");
        (button.Width, button.Height, button.ToolTip) = (32, 36, name);
        AutomationProperties.SetItemStatus(button, chosen ? L.T("Seleccionado") : "");
        return button;
    }

    // ---- Undo ----

    private void Remember(Action back, Action forth)
    {
        _redo.Clear();
        _undo.Add((back, forth));
        if (_undo.Count > 60) _undo.RemoveAt(0);
        Refresh();
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        var step = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(step);
        Replay(step.Back);
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        var step = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(step);
        Replay(step.Forth);
    }

    private void Replay(Action step)
    {
        _undoing = true;
        try { step(); } finally { _undoing = false; }
        Changed();
        // What had the keyboard may be gone, or be a button that is now off.
        if (IsMouseOver && !IsKeyboardFocusWithin) Focus();
    }

    /// <summary>Remembers where a card was, how wide and of which colour, if any of it has changed.</summary>
    private void RememberLook(BoardCard card, (double X, double Y, double Width, string Color) before)
    {
        var after = (card.X, card.Y, card.Width, card.Color);
        if (after == before) return;
        Remember(() => Look(card, before), () => Look(card, after));
    }

    private void Look(BoardCard card, (double X, double Y, double Width, string Color) look)
    {
        (card.X, card.Y, card.Width, card.Color) = look;
        if (Made(card) is not { } box) return;
        (box.Width, box.Background) = (card.Width, Paper(card.Color));
        Canvas.SetLeft(box, card.X);
        Canvas.SetTop(box, card.Y);
        // It may have been moved when the sheet was wider.
        if (card.X + card.Width > _wide) Spread(ActualWidth, ActualHeight - Bar_);
    }

    private void Changed()
    {
        Fit();
        Refresh();
        Hub.NotesChanged();
    }

    private void Refresh()
    {
        (_undoButton.IsEnabled, _redoButton.IsEnabled) = (_undo.Count > 0, _redo.Count > 0);
        // On a narrow page the inks take the place of the buttons that add cards.
        _noteButton.Visibility = _keyButton.Visibility = _tool == Tool.Pen && ActualWidth is > 0 and < 660 ? Visibility.Collapsed : Visibility.Visible;
        _empty.Visibility = _data.Cards.Count == 0 && _drawing.Strokes.Count == 0 && _tool == Tool.Move ? Visibility.Visible : Visibility.Hidden;
    }

    private void OnStrokes(object? sender, StrokeCollectionChangedEventArgs e)
    {
        using var stream = new MemoryStream();
        if (_drawing.Strokes.Count > 0) _drawing.Strokes.Save(stream);
        _data.Ink = stream.Length > 0 ? stream.ToArray() : null;
        var (added, removed) = (e.Added, e.Removed);
        if (!_undoing) Remember(() =>
        {
            _drawing.Strokes.Remove(new StrokeCollection(added.Where(_drawing.Strokes.Contains)));
            _drawing.Strokes.Add(removed);
        }, () =>
        {
            _drawing.Strokes.Remove(new StrokeCollection(removed.Where(_drawing.Strokes.Contains)));
            _drawing.Strokes.Add(added);
        });
        Changed();
    }

    /// <summary>The sheet takes the size of the page. If what it holds is wider, it is shown smaller, never moved.</summary>
    private void Spread(double width, double height)
    {
        var needed = _drawing.Strokes.Count > 0 ? _drawing.Strokes.GetBounds().Right : 0;
        foreach (var card in _data.Cards) needed = Math.Max(needed, card.X + Math.Clamp(card.Width, CardLeast, CardMost));
        _surface.Width = _wide = Math.Max(width, needed);
        var scale = width / _wide;
        _surface.LayoutTransform = scale < 0.999 ? new ScaleTransform(scale, scale) : Transform.Identity;
        _low = height / scale;
    }

    /// <summary>The sheet is as tall as what it holds, with some room to go on below.</summary>
    private void Fit()
    {
        double bottom = _drawing.Strokes.Count > 0 ? _drawing.Strokes.GetBounds().Bottom : 0;
        foreach (FrameworkElement card in _cards.Children)
        {
            var tall = card.ActualHeight;
            if (tall == 0) { card.Measure(new Size(card.Width, double.PositiveInfinity)); tall = card.DesiredSize.Height; }
            bottom = Math.Max(bottom, ((BoardCard)card.Tag).Y + tall);
        }
        _surface.Height = bottom <= _low - 12 ? _low : bottom + 200;
    }

    // ---- Cards ----

    private void AddCard(CardKind kind)
    {
        Use(Tool.Move);
        Sounds.Play(Cue.Note);
        // In the first hole in view where it fits, as wide as the hole; with none left, below everything.
        var tall = kind == CardKind.Key ? 128 : 96.0;
        var others = Others(null);
        var spot = BoardFit.Fit(others, InView, _ => tall, 0, 0) ?? BoardFit.Fit(others, InView with { Height = 100_000 }, _ => tall, 0, 0) ?? new Area(BoardFit.Side, BoardFit.Side, BoardFit.Usual, tall);
        var card = new BoardCard { Id = Guid.NewGuid().ToString("N"), Kind = kind, X = spot.X, Y = spot.Y, Width = spot.Width, Color = Papers[0].Hex };
        _loose.Add(card);
        _data.Cards.Add(card);
        var made = Card(card, fresh: true);
        _cards.Children.Add(made);
        Stack();
        Remember(() => TakeOff(card), () => PutBack(card, _data.Cards.Count));
        Changed();
        Bar.Describe();
        if (spot.Bottom > InView.Bottom) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => _view.ScrollToVerticalOffset(spot.Y - BoardFit.Side));
        if (made.Resources["First"] is TextBox first) Write(first);
    }

    // ---- Tidying ----

    /// <summary>The part of the board that can be seen, without its margins.</summary>
    private Area InView => new(BoardFit.Side, _view.VerticalOffset + BoardFit.Side, _wide - 2 * BoardFit.Side, Math.Max(100, _low - 2 * BoardFit.Side));

    private List<Area> Others(BoardCard? card) => _cards.Children.OfType<Border>().Where(b => b.Tag != card).Select(b => { var c = (BoardCard)b.Tag; return new Area(c.X, c.Y, c.Width, Tall(b)); }).ToList();

    private static double Tall(Border box)
    {
        if (box.ActualHeight > 0) return box.ActualHeight;
        box.Measure(new Size(box.Width, double.PositiveInfinity));
        return box.DesiredSize.Height;
    }

    /// <summary>
    /// Gives a card the place and width with which what it says fits among the others. It does nothing when it already
    /// fits, or when there is no hole for it.
    /// </summary>
    /// <param name="here">Only in the hole it is in, without taking it elsewhere.</param>
    private void Settle(BoardCard card, Border box, bool here)
    {
        var others = Others(card);
        var now = new Area(card.X, card.Y, card.Width, Tall(box));
        if (!others.Any(o => o.Touches(now)) && (here || now.Bottom <= InView.Bottom + BoardFit.Gap || now.Height > InView.Height)) return;
        var known = new Dictionary<double, double>();
        double At(double width)
        {
            if (known.TryGetValue(width, out var tall)) return tall;
            box.Width = width;
            box.Measure(new Size(width, double.PositiveInfinity));
            return known[width] = box.DesiredSize.Height;
        }
        // By its middle when it was dropped on a hole narrower than itself.
        var place = here ? BoardFit.Fit(others, InView, At, card.X, card.Y, holding: true) ?? BoardFit.Fit(others, InView, At, card.X + card.Width / 2, card.Y + 15, holding: true) : BoardFit.Fit(others, InView, At, card.X, card.Y);
        box.Width = card.Width;
        if (place is not { } to) return;
        var from = new Point(card.X, card.Y);
        (card.X, card.Y, card.Width) = (to.X, to.Y, to.Width);
        box.Width = card.Width;
        Canvas.SetLeft(box, card.X);
        Canvas.SetTop(box, card.Y);
        if (!Hub.Settings.Animations) return;
        foreach (var (side, start, end) in new[] { (Canvas.LeftProperty, from.X, card.X), (Canvas.TopProperty, from.Y, card.Y) })
            box.BeginAnimation(side, new System.Windows.Media.Animation.DoubleAnimation(start, end, TimeSpan.FromMilliseconds(260)) { EasingFunction = Ui.Ease, FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop });
    }

    private void Guide(double? x, double? y)
    {
        if (x is not null && _lineX.Visibility != Visibility.Visible || y is not null && _lineY.Visibility != Visibility.Visible) Sounds.Play(Cue.Snap, 0.5, 1.12);
        (_lineX.Visibility, _lineY.Visibility) = (x is null ? Visibility.Hidden : Visibility.Visible, y is null ? Visibility.Hidden : Visibility.Visible);
        if (x is { } left) _lineX.Margin = new Thickness(left, 0, 0, 0);
        if (y is { } top) _lineY.Margin = new Thickness(0, top, 0, 0);
    }

    private void TakeOff(BoardCard card)
    {
        _data.Cards.Remove(card);
        if (Made(card) is { } made) _cards.Children.Remove(made);
    }

    private void PutBack(BoardCard card, int at)
    {
        _data.Cards.Insert(Math.Clamp(at, 0, _data.Cards.Count), card);
        _cards.Children.Add(Card(card));
        Stack();
    }

    private Border? Made(BoardCard card) => _cards.Children.OfType<Border>().FirstOrDefault(b => b.Tag == card);

    private void Stack()
    {
        for (var i = 0; i < _data.Cards.Count; i++) if (Made(_data.Cards[i]) is { } made) Panel.SetZIndex(made, i);
    }

    private void Remove(BoardCard card)
    {
        var at = _data.Cards.IndexOf(card);
        TakeOff(card);
        Remember(() => PutBack(card, at), () => TakeOff(card));
        Changed();
        Bar.Say(card.Kind == CardKind.Key ? L.T("Clave borrada. Puedes deshacerlo") : L.T("Nota borrada. Puedes deshacerlo"));
    }

    private Border Card(BoardCard card, bool fresh = false)
    {
        card.X = Math.Clamp(card.X, 0, _wide - CardLeast);
        card.Width = Math.Clamp(card.Width, CardLeast, Math.Min(CardMost, _wide - card.X));
        var box = new Border { Tag = card, Width = card.Width, CornerRadius = new CornerRadius(14), Background = Paper(card.Color), BorderThickness = new Thickness(1) };
        box.Paint(BorderBrushProperty, "GlassFill");
        Canvas.SetLeft(box, card.X);
        Canvas.SetTop(box, card.Y);

        var close = Ui.IconPress(Ui.CloseIcon, card.Kind == CardKind.Key ? L.T("Borrar clave") : L.T("Borrar nota"), () => Remove(card), 28, 15);
        Button color = null!;
        color = Ui.IconPress(Ui.MoreIcon, L.T("Color de la tarjeta"), () =>
        {
            var menu = Ui.Menu();
            foreach (var (hex, name) in Papers) menu.Item(name, () => { var before = (card.X, card.Y, card.Width, card.Color); card.Color = hex; box.Background = Paper(hex); RememberLook(card, before); Changed(); }, ticked: card.Color == hex);
            Bar.Pop(menu, color);
        }, 28, 17);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Opacity = 0, Children = { color, close } };
        var grip = new Border { Width = 26, Height = 3, CornerRadius = new CornerRadius(1.5), Opacity = 0.7, IsHitTestVisible = false }.Paint(BackgroundProperty, "GlassFill2");
        var handle = new Grid { Height = 30, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Children = { grip, buttons } };
        DockPanel.SetDock(handle, Dock.Top);
        var body = card.Kind == CardKind.Key ? KeyBody(card, box, fresh) : NoteBody(card, box);
        body.Margin = new Thickness(11, 0, 11, 12);

        var corner = new Thumb { Width = 14, Cursor = Cursors.SizeWE, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Right, Focusable = false, Margin = new Thickness(0, 30, -4, 0) };
        corner.DragDelta += (_, e) => box.Width = card.Width = Math.Clamp(card.Width + e.HorizontalChange, CardLeast, Math.Min(CardMost, _wide - card.X));
        var start = (card.X, card.Y, card.Width, card.Color);
        corner.DragStarted += (_, _) => _loose.Remove(card);
        corner.DragStarted += (_, _) => start = (card.X, card.Y, card.Width, card.Color);
        corner.DragCompleted += (_, _) => { RememberLook(card, start); Changed(); };
        box.Child = new Grid { Children = { new DockPanel { Children = { handle, body } }, corner } };

        void Light() => buttons.Opacity = box.IsMouseOver || box.IsKeyboardFocusWithin ? 1 : 0;
        box.MouseEnter += (_, _) => Light();
        box.MouseLeave += (_, _) => Light();
        box.IsKeyboardFocusWithinChanged += (_, _) => Light();
        box.SizeChanged += (_, e) =>
        {
            Fit();
            // It gets wider as it is written, instead of growing over the card below.
            if (e.HeightChanged && _loose.Contains(card) && !_undoing) Settle(card, box, here: true);
        };
        box.IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (box.IsKeyboardFocusWithin || !_loose.Contains(card)) return;
            var before = (card.X, card.Y, card.Width, card.Color);
            Settle(card, box, here: false);
            RememberLook(card, before);
            Changed();
        };

        Point? from = null;
        List<Area> near = [];
        handle.MouseLeftButtonDown += (_, e) =>
        {
            var at = e.GetPosition(_surface);
            from = new Point(at.X - card.X, at.Y - card.Y);
            start = (card.X, card.Y, card.Width, card.Color);
            near = Others(card);
            handle.CaptureMouse();
            _data.Cards.Remove(card);
            _data.Cards.Add(card);
            Stack();
        };
        handle.MouseMove += (_, e) =>
        {
            if (from is not { } hold) return;
            var at = e.GetPosition(_surface);
            _loose.Remove(card);
            var wanted = new Area(Math.Clamp(at.X - hold.X, 0, _wide - card.Width), Math.Max(0, at.Y - hold.Y), card.Width, Tall(box));
            // With Alt, exactly where the hand says.
            var (x, y, lineX, lineY) = Keyboard.Modifiers == ModifierKeys.Alt ? (wanted.X, wanted.Y, null, null) : BoardFit.Snap(wanted, near, _wide);
            (card.X, card.Y) = (Math.Clamp(x, 0, _wide - card.Width), Math.Max(0, y));
            Guide(lineX, lineY);
            Canvas.SetLeft(box, card.X);
            Canvas.SetTop(box, card.Y);
        };
        handle.MouseLeftButtonUp += (_, _) => handle.ReleaseMouseCapture();
        handle.LostMouseCapture += (_, _) => { if (from is null) return; from = null; Guide(null, null); if (Keyboard.Modifiers != ModifierKeys.Alt && (start.X, start.Y) != (card.X, card.Y)) Settle(card, box, here: true); RememberLook(card, start); Changed(); };
        return box;
    }

    private FrameworkElement NoteBody(BoardCard card, Border box)
    {
        var (place, text) = Field(card.Text, L.T("Escribe una nota"), 15, lines: true);
        text.TextChanged += (_, _) => { card.Text = text.Text; Hub.NotesChanged(); };
        box.Resources["First"] = text;
        return place;
    }

    private FrameworkElement KeyBody(BoardCard card, Border box, bool fresh)
    {
        var secret = Secret.Unlock(card.Locked);
        Button see = null!;
        var open = fresh || secret is "";
        var (name, title) = Field(card.Title, L.T("¿De qué es?"), 15, lines: false);
        title.FontWeight = FontWeights.Medium;
        title.TextChanged += (_, _) => { card.Title = title.Text; Name(); Hub.NotesChanged(); };
        box.Resources["First"] = title;

        var (place, text) = Field(secret ?? "", L.T("Pega aquí la clave"), 14.5, lines: true);
        text.AcceptsReturn = false;
        text.FontFamily = new FontFamily("Consolas");
        text.TextChanged += (_, _) => { card.Locked = Secret.Lock(text.Text); Hub.NotesChanged(); };
        var dots = Ui.Words(secret is null ? L.T("No se puede leer en este PC") : "••••••••••", secret is null ? 13 : 16);
        dots.VerticalAlignment = VerticalAlignment.Center;
        dots.Margin = new Thickness(3, 0, 0, 0);

        void Show()
        {
            (place.Visibility, dots.Visibility) = open ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
            see.Content = Ui.Icon(open ? Ui.HideIcon : Ui.SeeIcon, 19);
            see.ToolTip = open ? L.T("Ocultar") : L.T("Ver o cambiar");
            Name();
        }
        void Name() => AutomationProperties.SetName(see, (open ? L.F($"Ocultar la clave {card.Title}") : L.F($"Ver o cambiar la clave {card.Title}")).TrimEnd());
        see = Ui.IconPress(Ui.SeeIcon, L.T("Ver"), () => { open = !open; Show(); }, 32, 19);
        var copy = Ui.IconPress(Ui.CopyIcon, L.T("Copiar la clave"), () => Copy(text.Text), 32, 18);
        Show();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Children = { see, copy } };
        DockPanel.SetDock(buttons, Dock.Right);
        place.VerticalAlignment = VerticalAlignment.Center;
        var line = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 2, 2, 2), Margin = new Thickness(0, 7, 0, 0), MinHeight = 36, Child = new DockPanel { Children = { buttons, new Grid { Children = { dots, place } } } } }.Paint(BackgroundProperty, "GlassFill");
        return new StackPanel { Children = { name, line } };
    }

    private void Copy(string secret)
    {
        if (secret.Length == 0) { Bar.Say(L.T("Todavía no hay ninguna clave que copiar")); return; }
        var data = new DataObject();
        data.SetText(secret);
        // Windows leaves it out of the clipboard history and does not send it to other devices.
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
        try { Clipboard.SetDataObject(data, copy: true); Bar.Say(L.T("Clave copiada")); }
        catch (COMException) { Bar.Say(L.T("Otro programa está usando el portapapeles. Inténtalo de nuevo")); }
    }
}
