using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A sheet that grows downwards, with notes and keys to place anywhere and ink on top of them.</summary>
public sealed class BoardPage : BarPage
{
    private enum Tool { Move, Pen, Eraser }

    private const double Wide = 820, Bar_ = 51, Low = 440 - Bar_, CardLeast = 150, CardMost = 460;
    private static readonly (string Hex, string Name)[] Papers = [("#2C313B", "Gris"), ("#2B3A55", "Azul"), ("#1F4D46", "Verde"), ("#6B2E3C", "Vino"), ("#5A4A7D", "Violeta"), ("#6A5426", "Ocre")];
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
    private readonly Button _undoButton;
    private readonly TextBlock _empty;
    private readonly List<Action> _undo = [];
    private bool _undoing;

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

        _empty = Ui.Words("Guarda una nota o una clave, o dibuja lo que quieras.", 15, "GlassSoft");
        (_empty.HorizontalAlignment, _empty.VerticalAlignment, _empty.IsHitTestVisible) = (HorizontalAlignment.Center, VerticalAlignment.Center, false);
        _surface = new Grid { Width = Wide, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = true, Background = Brushes.Transparent, Children = { _empty, _cards, _drawing } };
        _view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _surface, Focusable = false };
        // The scroll bar lies over the sheet instead of making it narrower.
        _view.Style = Ui.Look("OverScroll");

        _undoButton = Ui.IconPress(Ui.UndoIcon, "Deshacer", Undo, 36, 20);
        var note = Named(Ui.NoteIcon, "Nota", () => AddCard(CardKind.Note));
        var key = Named(Ui.KeyIcon, "Clave", () => AddCard(CardKind.Key));
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { _undoButton, note, key } };
        DockPanel.SetDock(right, Dock.Right);
        var head = new Border { Height = Bar_, Padding = new Thickness(10, 7, 10, 7), BorderThickness = new Thickness(0, 0, 0, 1), Child = new DockPanel { LastChildFill = false, Children = { right, _tools, _pens } } }.Paint(BorderBrushProperty, "GlassFill");
        DockPanel.SetDock(head, Dock.Top);
        Child = new DockPanel { Children = { head, _view } };

        foreach (var card in _data.Cards.ToList()) _cards.Children.Add(Card(card));
        PreviewKeyDown += (_, e) =>
        {
            // Inside a box, undo belongs to its text.
            if (e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBox) return;
            Undo();
            e.Handled = true;
        };
        Use(_tool);
        Fit();
    }

    public override string Hint => _tool switch
    {
        Tool.Pen => "Dibuja en cualquier parte, también sobre las notas",
        Tool.Eraser => "Pasa sobre un trazo para borrarlo",
        _ => _data.Cards.Count > 0 ? "Arrastra una tarjeta por su parte de arriba" : "",
    };

    // ---- Tools ----

    private static Button Named(string glyph, string text, Action click)
    {
        var icon = Ui.Icon(glyph, 20);
        icon.Margin = new Thickness(0, 0, 7, 0);
        var button = Ui.Press(new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } }, "Añadir " + text.ToLowerInvariant(), click);
        (button.Height, button.Padding, button.Margin, button.FontSize) = (36, new Thickness(12, 0, 14, 0), new Thickness(6, 0, 0, 0), 14.5);
        Ui.SetRound(button, new CornerRadius(18));
        return button.Paint(BackgroundProperty, "GlassFill").Paint(Control.ForegroundProperty, "GlassInk");
    }

    private void Use(Tool tool)
    {
        _tool = tool;
        _tools.Children.Clear();
        foreach (var (kind, glyph, name) in new[] { (Tool.Move, Ui.PointerIcon, "Mover y escribir"), (Tool.Pen, Ui.PenIcon, "Dibujar"), (Tool.Eraser, Ui.EraserIcon, "Borrar trazos") })
        {
            var on = kind == tool;
            var button = Ui.IconPress(glyph, name, () => { Use(kind); Bar.Describe(); }, 36, 21);
            button.Margin = new Thickness(0, 0, 4, 0);
            AutomationProperties.SetItemStatus(button, on ? "Seleccionada" : "");
            if (on) button.Paint(BackgroundProperty, "GlassInk").Paint(Control.ForegroundProperty, "GlassOnInk");
            _tools.Children.Add(button);
        }

        _pens.Children.Clear();
        if (tool == Tool.Pen)
        {
            foreach (var (hex, name) in Inks) _pens.Children.Add(Dot(hex, "Tinta: " + name, _ink == hex, () => { _ink = hex; Use(Tool.Pen); }));
            foreach (var (thick, name) in new[] { (false, "Trazo fino"), (true, "Trazo grueso") })
            {
                var line = new Border { Width = 18, Height = thick ? 6 : 2.5, CornerRadius = new CornerRadius(3) }.Paint(BackgroundProperty, "GlassInk");
                var button = Ui.Press(line, name, () => { _thick = thick; Use(Tool.Pen); });
                (button.Width, button.Height, button.ToolTip, button.Margin) = (34, 36, name, new Thickness(thick ? 0 : 8, 0, 0, 0));
                AutomationProperties.SetItemStatus(button, _thick == thick ? "Seleccionado" : "");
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
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch (FormatException) { return Of(Papers[0].Hex); }
    }

    private static Button Dot(string hex, string name, bool chosen, Action click)
    {
        var dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Ui.Brush(Of(hex)) };
        var ring = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2), Child = dot };
        if (chosen) ring.Paint(BorderBrushProperty, "GlassInk");
        var button = Ui.Press(ring, name, click, "TileButton");
        (button.Width, button.Height, button.ToolTip) = (32, 36, name);
        AutomationProperties.SetItemStatus(button, chosen ? "Seleccionado" : "");
        return button;
    }

    // ---- Undo ----

    private void Remember(Action back)
    {
        _undo.Add(back);
        if (_undo.Count > 60) _undo.RemoveAt(0);
        Refresh();
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        var back = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _undoing = true;
        try { back(); } finally { _undoing = false; }
        Changed();
    }

    private void Changed()
    {
        Fit();
        Refresh();
        Hub.NotesChanged();
    }

    private void Refresh()
    {
        _undoButton.IsEnabled = _undo.Count > 0;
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
        });
        Changed();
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
        _surface.Height = bottom <= Low - 12 ? Low : bottom + 200;
    }

    // ---- Cards ----

    private void AddCard(CardKind kind)
    {
        Use(Tool.Move);
        // Beside what is already in view, not on top of it.
        var top = _view.VerticalOffset + 18;
        double x = 18, y = top;
        for (var i = 0; i < 40; i++)
        {
            (x, y) = (18 + i % 3 * 226, top + i / 3 * 60);
            if (!_data.Cards.Any(c => Math.Abs(c.X - x) < 200 && Math.Abs(c.Y - y) < 60)) break;
        }
        var card = new BoardCard { Id = Guid.NewGuid().ToString("N"), Kind = kind, X = x, Y = y, Color = Papers[kind == CardKind.Key ? 1 : 0].Hex };
        _data.Cards.Add(card);
        var made = Card(card, fresh: true);
        _cards.Children.Add(made);
        Stack();
        Remember(() => TakeOff(card));
        Changed();
        Bar.Describe();
        if (made.Resources["First"] is TextBox first) Write(first);
    }

    private void TakeOff(BoardCard card)
    {
        _data.Cards.Remove(card);
        if (Made(card) is { } made) _cards.Children.Remove(made);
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
        Remember(() =>
        {
            at = Math.Clamp(at, 0, _data.Cards.Count);
            _data.Cards.Insert(at, card);
            _cards.Children.Add(Card(card));
            Stack();
        });
        Changed();
        Bar.Say(card.Kind == CardKind.Key ? "Clave borrada. Puedes deshacerlo" : "Nota borrada. Puedes deshacerlo");
    }

    private Border Card(BoardCard card, bool fresh = false)
    {
        card.X = Math.Clamp(card.X, 0, Wide - CardLeast);
        card.Width = Math.Clamp(card.Width, CardLeast, Math.Min(CardMost, Wide - card.X));
        var box = new Border { Tag = card, Width = card.Width, CornerRadius = new CornerRadius(14), Background = Ui.Brush(Of(card.Color.Length > 0 ? card.Color : Papers[0].Hex)), BorderThickness = new Thickness(1) };
        box.Paint(BorderBrushProperty, "GlassFill");
        Canvas.SetLeft(box, card.X);
        Canvas.SetTop(box, card.Y);

        var close = Ui.IconPress(Ui.CloseIcon, card.Kind == CardKind.Key ? "Borrar clave" : "Borrar nota", () => Remove(card), 28, 15);
        Button color = null!;
        color = Ui.IconPress(Ui.MoreIcon, "Color de la tarjeta", () =>
        {
            var menu = Ui.Menu();
            foreach (var (hex, name) in Papers) menu.Item(name, () => { card.Color = hex; box.Background = Ui.Brush(Of(hex)); Changed(); }, ticked: card.Color == hex);
            Bar.Pop(menu, color);
        }, 28, 17);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Opacity = 0, Children = { color, close } };
        var grip = new Border { Width = 26, Height = 3, CornerRadius = new CornerRadius(1.5), Opacity = 0.7, IsHitTestVisible = false }.Paint(BackgroundProperty, "GlassFill2");
        var handle = new Grid { Height = 30, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Children = { grip, buttons } };
        DockPanel.SetDock(handle, Dock.Top);
        var body = card.Kind == CardKind.Key ? KeyBody(card, box, fresh) : NoteBody(card, box);
        body.Margin = new Thickness(11, 0, 11, 12);

        var corner = new Thumb { Width = 14, Cursor = Cursors.SizeWE, Opacity = 0, HorizontalAlignment = HorizontalAlignment.Right, Focusable = false, Margin = new Thickness(0, 30, -4, 0) };
        corner.DragDelta += (_, e) => box.Width = card.Width = Math.Clamp(card.Width + e.HorizontalChange, CardLeast, Math.Min(CardMost, Wide - card.X));
        corner.DragCompleted += (_, _) => Changed();
        box.Child = new Grid { Children = { new DockPanel { Children = { handle, body } }, corner } };

        void Light() => buttons.Opacity = box.IsMouseOver || box.IsKeyboardFocusWithin ? 1 : 0;
        box.MouseEnter += (_, _) => Light();
        box.MouseLeave += (_, _) => Light();
        box.IsKeyboardFocusWithinChanged += (_, _) => Light();
        box.SizeChanged += (_, _) => Fit();

        Point? from = null;
        handle.MouseLeftButtonDown += (_, e) =>
        {
            var at = e.GetPosition(_surface);
            from = new Point(at.X - card.X, at.Y - card.Y);
            handle.CaptureMouse();
            _data.Cards.Remove(card);
            _data.Cards.Add(card);
            Stack();
        };
        handle.MouseMove += (_, e) =>
        {
            if (from is not { } hold) return;
            var at = e.GetPosition(_surface);
            card.X = Math.Clamp(at.X - hold.X, 0, Wide - card.Width);
            card.Y = Math.Max(0, at.Y - hold.Y);
            Canvas.SetLeft(box, card.X);
            Canvas.SetTop(box, card.Y);
        };
        handle.MouseLeftButtonUp += (_, _) => handle.ReleaseMouseCapture();
        handle.LostMouseCapture += (_, _) => { if (from is null) return; from = null; Changed(); };
        return box;
    }

    private FrameworkElement NoteBody(BoardCard card, Border box)
    {
        var (place, text) = Field(card.Text, "Escribe una nota", 15, lines: true);
        text.TextChanged += (_, _) => { card.Text = text.Text; Hub.NotesChanged(); };
        box.Resources["First"] = text;
        return place;
    }

    private FrameworkElement KeyBody(BoardCard card, Border box, bool fresh)
    {
        var secret = Secret.Unlock(card.Locked);
        Button see = null!;
        var open = fresh || secret is "";
        var (name, title) = Field(card.Title, "¿De qué es?", 15, lines: false);
        title.FontWeight = FontWeights.Medium;
        title.TextChanged += (_, _) => { card.Title = title.Text; Name(); Hub.NotesChanged(); };
        box.Resources["First"] = title;

        var (place, text) = Field(secret ?? "", "Pega aquí la clave", 14.5, lines: true);
        text.AcceptsReturn = false;
        text.FontFamily = new FontFamily("Consolas");
        text.TextChanged += (_, _) => { card.Locked = Secret.Lock(text.Text); Hub.NotesChanged(); };
        var dots = Ui.Words(secret is null ? "No se puede leer en este PC" : "••••••••••", secret is null ? 13 : 16);
        dots.VerticalAlignment = VerticalAlignment.Center;
        dots.Margin = new Thickness(3, 0, 0, 0);

        void Show()
        {
            (place.Visibility, dots.Visibility) = open ? (Visibility.Visible, Visibility.Collapsed) : (Visibility.Collapsed, Visibility.Visible);
            see.Content = Ui.Icon(open ? Ui.HideIcon : Ui.SeeIcon, 19);
            see.ToolTip = open ? "Ocultar" : "Ver o cambiar";
            Name();
        }
        void Name() => AutomationProperties.SetName(see, $"{(open ? "Ocultar" : "Ver o cambiar")} la clave {card.Title}".TrimEnd());
        see = Ui.IconPress(Ui.SeeIcon, "Ver", () => { open = !open; Show(); }, 32, 19);
        var copy = Ui.IconPress(Ui.CopyIcon, "Copiar la clave", () => Copy(text.Text), 32, 18);
        Show();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Children = { see, copy } };
        DockPanel.SetDock(buttons, Dock.Right);
        place.VerticalAlignment = VerticalAlignment.Center;
        var line = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(6, 2, 2, 2), Margin = new Thickness(0, 7, 0, 0), MinHeight = 36, Child = new DockPanel { Children = { buttons, new Grid { Children = { dots, place } } } } }.Paint(BackgroundProperty, "GlassFill");
        return new StackPanel { Children = { name, line } };
    }

    private void Copy(string secret)
    {
        if (secret.Length == 0) { Bar.Say("Todavía no hay ninguna clave que copiar"); return; }
        var data = new DataObject();
        data.SetText(secret);
        // Windows leaves it out of the clipboard history and does not send it to other devices.
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(new byte[4]));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(new byte[4]));
        try { Clipboard.SetDataObject(data, copy: true); Bar.Say("Clave copiada"); }
        catch (COMException) { Bar.Say("Otro programa está usando el portapapeles. Inténtalo de nuevo"); }
    }
}
