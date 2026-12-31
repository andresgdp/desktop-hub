using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GameHub.Core;

namespace GameHub.App;

/// <summary>
/// How the bars look and where they are. Each change shows at once on the desktop; nothing has to be saved.
/// How the program behaves is in <see cref="Configuration"/>.
/// </summary>
public sealed class Personalize : OptionsDialog
{
    private static readonly (string Id, string Name, string Sign)[] Pages = [("lugar", "Lugar", Ui.PlaceIcon), ("barra", "Barra", Ui.BarIcon), ("cristal", "Cristal", Ui.DropIcon), ("pestanas", "Pestañas", Ui.TabsIcon)];
    private readonly Desk _desk;
    private readonly Hub _hub;
    private readonly ContentControl _tabs = new() { Focusable = false };
    // What each monitor shows, for its small picture.
    private readonly Dictionary<string, ImageSource> _screens = [];
    private string _dockId, _page;

    public Personalize(Desk desk, string dockId, string page) : base(desk, L.T("Personalizar"), 470, 780)
    {
        (_desk, _hub, _dockId, _page) = (desk, desk.Hub, dockId, page);
        _scroller.Margin = new Thickness(0, 18, -14, 0);
        DockPanel.SetDock(_tabs, Dock.Top);
        Body.Children.Add(new DockPanel { Children = { _tabs, _scroller } });
        // On the side where it does not cover the bar being changed, or on the other if there it would be over more bars.
        var area = Area;
        var edge = Bound.Edge;
        if (edge is DockEdge.Bottom or DockEdge.Top) Left = Bound.Align == 2 ? area.Left + 40 : area.Right - Width - 40;
        else if (edge == DockEdge.Left) Left = area.Right - Width - 40;
        else Left = area.Left + 40;
        var other = area.Left + area.Right - Width - Left;
        double Under(double left) => desk.Taken(new Rect(left * Dpi, Top * Dpi, Width * Dpi, Height * Dpi));
        if (Under(other) < Under(Left)) Left = other;
        Build();
        _desk.Moved += Build;
        Closed += (_, _) => _desk.Moved -= Build;
        _ = ShowScreenAsync();
    }

    public string DockId => _dockId;
    private DockConfig Bound => _hub.Settings.Docks.FirstOrDefault(d => d.Id == _dockId) ?? _hub.Settings.Docks[0];

    /// <summary>The same page, for another bar.</summary>
    public void Point(string dockId)
    {
        if (dockId == _dockId) return;
        _dockId = dockId;
        if (_page is "lugar" or "barra") Build();
    }

    public void Go(string dockId, string page)
    {
        (_dockId, _page) = (dockId, page);
        Build();
    }

    private async Task ShowScreenAsync()
    {
        foreach (var display in Displays.All)
            _screens[display.Id] = (await Task.Run(() => Wallpaper.Take(new Int32Rect(display.Bounds.X, display.Bounds.Y, 1, 1)))).Small();
        if (_page is "lugar" or "barra") Build();
    }

    private void Change(Action<HubSettings> change, bool rebuild = false)
    {
        _hub.ChangeSettings(change);
        if (rebuild) Build();
    }

    private void Build()
    {
        _tabs.Content = Row(Pages.Select(p => (L.T(p.Name), p.Id)), _page, id => { _page = id; _scroller.ScrollToTop(); Build(); }, L.T("Apartado"), 13.5, signs: Pages.Select(p => p.Sign).ToArray());
        _content.Children.Clear();
        if (_hub.Settings.Docks.All(d => d.Id != _dockId)) _dockId = "main";
        switch (_page)
        {
            case "lugar": Place(); break;
            case "barra": Bar(); break;
            case "cristal": GlassPage(); break;
            default: Sections(); break;
        }
    }

    // ---- Pieces ----

    /// <summary>A map of each monitor. With several, the places of any of them take the bar there.</summary>
    private void Map(bool spots)
    {
        var several = Displays.All.Count > 1;
        foreach (var display in Displays.All)
        {
            // Without places to offer, one with no bars has nothing to choose.
            if (several && !spots && _hub.Settings.Docks.All(d => Displays.Named(d.Screen) != display)) continue;
            if (several)
            {
                var name = Ui.Words(display.Name, 13.5, "GlassSoft");
                name.Margin = new Thickness(2, display.Primary ? 0 : 12, 0, 6);
                _content.Children.Add(name);
            }
            Map(display, spots);
        }
        var many = _hub.Settings.Docks.Count > 1;
        var chosenName = _dockId == "main" ? "Hub" : _hub.Section(_dockId)?.Name ?? L.T("Otra");
        var about = Ui.Words(many ? L.F($"Estás cambiando: {chosenName}.") + " " + L.T("Toca otra barra para elegirla.") : L.T("Toca una marca para llevar la barra allí."), 13.5, "GlassSoft");
        about.Margin = new Thickness(2, 8, 0, 0);
        _content.Children.Add(about);
    }

    /// <summary>
    /// A small picture of the screen with every bar where it is now. Touching one chooses it. With <paramref name="spots"/>,
    /// it also offers the recommended places for the chosen one.
    /// </summary>
    private void Map(Display display, bool spots)
    {
        const double width = 400;
        // Of pixels, counted from the corner of this monitor.
        double scale = width / display.Bounds.Width, height = display.Bounds.Height * scale;
        var area = display.Area(1);
        area.Offset(-display.Bounds.X, -display.Bounds.Y);
        var here = Displays.Named(Bound.Screen) == display;
        var screen = new Canvas { Width = width, Height = height };
        var back = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(14), Background = !_screens.TryGetValue(display.Id, out var picture) ? Brushes.Black : new ImageBrush(picture) { Stretch = Stretch.UniformToFill }, BorderThickness = new Thickness(1) };
        back.Paint(Border.BorderBrushProperty, "GlassFill2");
        screen.Children.Add(back);
        if (spots)
            foreach (var edge in Enum.GetValues<DockEdge>())
                for (var align = 0; align < 3; align++)
                {
                    var side = edge is DockEdge.Left or DockEdge.Right;
                    double inset = 11 + Bound.Gap * display.Scale * scale, share = align / 2.0;
                    double left = area.Left * scale, top = area.Top * scale, w = area.Width * scale, h = area.Height * scale;
                    var center = side
                        ? new Point(edge == DockEdge.Left ? left + inset : left + w - inset, top + 52 + (h - 104) * share)
                        : new Point(left + 62 + (w - 124) * share, edge == DockEdge.Top ? top + inset : top + h - inset);
                    if (here && Bound.X is null && Bound.Edge == edge && Bound.Align == align) continue;
                    var mark = new Border { Width = side ? 7 : 34, Height = side ? 28 : 7, CornerRadius = new CornerRadius(3.5), Background = Ui.Brush(Color.FromArgb(0x58, 255, 255, 255)), BorderBrush = Ui.Brush(Color.FromArgb(0x70, 0, 0, 0)), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center };
                    var name = (edge switch { DockEdge.Top => L.T("Arriba"), DockEdge.Bottom => L.T("Abajo"), DockEdge.Left => L.T("Izquierda"), _ => L.T("Derecha") }) + ", " + (side ? new[] { L.T("arriba"), L.T("al centro"), L.T("abajo") } : [L.T("a la izquierda"), L.T("al centro"), L.T("a la derecha")])[align];
                    var (e, a) = (edge, align);
                    var spot = Ui.Press(mark, name, () => Change(_ => { Bound.Screen = display.Primary ? null : display.Id; Layout.Settle(Bound, e, a); }, rebuild: true), "TileButton");
                    (spot.Width, spot.Height, spot.ToolTip) = (side ? 26 : 54, side ? 46 : 26, name);
                    Put(spot, center);
                }
        foreach (var dock in _hub.Settings.Docks.OrderBy(d => d.Id == _dockId))
        {
            if (Displays.Named(dock.Screen) != display || _desk.WhereIs(dock.Id) is not { } shape) continue;
            shape.Offset(-display.Bounds.X, -display.Bounds.Y);
            var chosen = dock.Id == _dockId;
            var holds = _hub.Settings.Sections.FirstOrDefault(x => x.Visible && x.DockId == dock.Id);
            var sign = dock.Id == "main" ? Ui.GridIcon : holds is null ? Ui.BarIcon : Signs.For(holds);
            double w = Math.Max(30, shape.Width * scale), h = Math.Max(24, shape.Height * scale);
            var pill = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(Math.Min(12, Math.Min(w, h) / 2)), Background = Ui.Brush(chosen ? Colors.White : Color.FromArgb(0xB8, 0x16, 0x19, 0x20)), BorderBrush = Ui.Brush(Color.FromArgb(chosen ? (byte)0 : (byte)0x80, 255, 255, 255)), BorderThickness = new Thickness(1), Child = Widgets.Glyph(sign, chosen ? Ui.Brush(Color.FromRgb(0x10, 0x11, 0x14)) : Brushes.White, 17, 1.4) };
            var name = dock.Id == "main" ? "Hub" : holds?.Name ?? L.T("Otra");
            var pick = Ui.Press(pill, L.F($"Barra {name}") + (chosen ? L.T(" (actual)") : ""), () => { if (_dockId != dock.Id) { _dockId = dock.Id; Build(); } }, "TileButton");
            pick.ToolTip = name;
            (pick.Width, pick.Height) = (w, h);
            Put(pick, new Point(Math.Clamp((shape.X + shape.Width / 2) * scale, w / 2 + 3, width - w / 2 - 3), Math.Clamp((shape.Y + shape.Height / 2) * scale, h / 2 + 3, height - h / 2 - 3)));
        }
        _content.Children.Add(new Viewbox { Child = screen, Stretch = Stretch.Uniform });

        void Put(FrameworkElement e, Point center)
        {
            Canvas.SetLeft(e, center.X - e.Width / 2);
            Canvas.SetTop(e, center.Y - e.Height / 2);
            screen.Children.Add(e);
        }
    }

    // ---- Pages ----

    private void Place()
    {
        Head(L.T("Dónde va en la pantalla"), sign: Ui.PlaceIcon);
        Map(spots: true);
        _content.Children.Add(Quiet(L.T("Moverlas con el mouse"), _desk.Arrange, Ui.MoveIcon));
        Range(L.T("Tamaño"), Bound.Size, 60, 150, " %", v => Change(_ => Bound.Size = v), Ui.SizeIcon);
        Range(L.T("Distancia al borde"), Bound.Gap, 0, 120, " px", v => Change(s => { if (s.SameGap) Layout.Space(s, v); else Bound.Gap = v; }), Ui.GapIcon);
        if (_hub.Settings.Docks.Count > 1)
            _content.Children.Add(Toggle(L.T("La misma en todas las barras"), _hub.Settings.SameGap, v => Change(s => { s.SameGap = v; if (v) Layout.Space(s, Bound.Gap); })));
        OpenSize();
        Reset(L.T("Restablecer el lugar y el tamaño"), L.T("Lugar y tamaño de esta barra restablecidos"), d =>
        {
            var plain = new DockConfig { Id = d.Id };
            // A bar of its own goes back to its side, not over the hub.
            if (d.Id == "main") Layout.Settle(d, plain.Edge, plain.Align); else Layout.Settle(d, d.Edge, 1);
            (d.Size, d.Long, d.Deep, d.Things) = (plain.Size, null, null, plain.Things);
            if (!_hub.Settings.SameGap) d.Gap = plain.Gap;
        });
    }

    /// <summary>Puts back as at first what this page changes of the chosen bar, and only that. It can be undone.</summary>
    private void Reset(string text, string said, Action<DockConfig> reset)
    {
        _content.Children.Add(Quiet(text, () =>
        {
            var before = Bound.Copy();
            Change(_ => reset(Bound), rebuild: true);
            _hub.Undoable(said, () => Change(s => { var i = s.Docks.FindIndex(d => d.Id == before.Id); if (i >= 0) s.Docks[i] = before; }, rebuild: true));
        }, Ui.UndoIcon));
    }

    /// <summary>The same size that is given by dragging the edges of the open bar.</summary>
    private void OpenSize()
    {
        if (_desk.Bar(Bound.Id) is not { } bar) return;
        Head(L.T("Tamaño al abrirse"), L.T("Es el mismo que cambias al arrastrar los bordes de la barra abierta, fijada o no. Doble clic en un borde vuelve al normal."), Ui.OpenIcon);
        if (bar.ShowsPage)
        {
            var (now, least, most) = bar.Sides;
            Range(L.T("Ancho"), now.Width, least.Width, most.Width, " px", v => Hold(() => bar.Hold(new Size(v, bar.Sides.Now.Height))), Ui.WideIcon, 10);
            Range(L.T("Alto"), now.Height, least.Height, most.Height, " px", v => Hold(() => bar.Hold(new Size(bar.Sides.Now.Width, v))), Ui.TallIcon, 10);
            return;
        }
        var fits = bar.Fits;
        SizePicker picker = null!;
        picker = new SizePicker(fits.Columns, fits.Rows, Bound.Edge is DockEdge.Left or DockEdge.Right, (columns, rows) => { Hold(() => bar.Hold(columns, rows)); Show(); });
        _content.Children.Add(picker);
        Range(L.T("Tamaño de los elementos"), Bound.Things, 70, 150, " %", v =>
        {
            var (columns, rows) = bar.Fits;
            // The same things as before still fit.
            Hold(() => { Bound.Things = v; if (Bound.Long is not null) bar.Hold(columns, rows); });
            Show();
        }, Ui.GridIcon, 5);

        void Hold(Action change) { Change(_ => change()); _desk.Peek(Bound.Id); }
        void Show() { var (columns, rows) = bar.Fits; picker.Show(columns, rows); }
    }

    private void Bar()
    {
        if (_hub.Settings.Docks.Count > 1) { Head(L.T("Qué barra"), sign: Ui.BarIcon); Map(spots: false); }
        // What is seen at rest depends on it.
        Head(L.T("Forma en reposo"), sign: Ui.ShapeIcon);
        _content.Children.Add(Row([(L.T("Barra"), DockShape.Bar), (L.T("Gota"), DockShape.Drop), (L.T("Línea"), DockShape.Line)], Bound.Shape, v => Change(_ => Bound.Shape = v, rebuild: true), L.T("Forma"), signs: [Ui.BarIcon, "M19,12 A7,7 0 1 1 5,12 A7,7 0 1 1 19,12", "M4,12 H20"]));
        if (Bound.Id != "main" && _hub.Section(Bound.Id) is { } own)
        {
            Head(L.T("Cómo se presenta"), sign: Ui.SeeIcon);
            _content.Children.Add(Row([(L.T("Icono"), SignLook.Icon), (L.T("Nombre"), SignLook.Name), (L.T("Ambos"), SignLook.Both), (L.T("Nada"), SignLook.None)], Bound.Sign, v => Change(_ => Bound.Sign = v), L.T("Cómo se presenta")));
            var signs = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var (id, plain, data) in Signs.All)
            {
                var name = L.T(plain);
                var chosen = Signs.IdFor(own) == id;
                var sign = Ui.IconPress(data, name, () => { _hub.EditLayout(_ => own.Icon = id); Build(); }, 46, 25);
                Ui.SetRound(sign, new CornerRadius(14));
                sign.Margin = new Thickness(0, 0, 8, 8);
                sign.Paint(BackgroundProperty, chosen ? "GlassInk" : "GlassFill").Paint(ForegroundProperty, chosen ? "GlassOnInk" : "GlassInk");
                signs.Children.Add(sign);
            }
            _content.Children.Add(signs);
        }
        Head(L.T("Al abrirse"), sign: Ui.OpenIcon);
        _content.Children.Add(Toggle(L.T("Mantener abierta"), Bound.Pinned is not null, v => Change(s => Bound.Pinned = v ? s.Sections.FirstOrDefault(x => x.Visible && x.DockId == Bound.Id)?.Id : null)));
        _content.Children.Add(Ui.Words(L.T("Para fijar una pestaña concreta, usa la chincheta de la barra abierta."), 13.5, "GlassSoft"));
        Head(Bound.Id == "main" ? L.T("Qué se ve en reposo") : L.T("Qué más se ve en reposo"), Bound.Shape switch { DockShape.Line => L.T("Con la forma de línea no se muestra nada."), DockShape.Drop => L.T("En la gota cabe solo el primero."), _ => null }, Ui.SeeIcon);
        var dock = Bound;
        var on = dock.Widgets;
        var order = new StackPanel();
        // The list never moves under the pointer; the order is changed apart.
        foreach (var (kind, plain, sign) in Widgets.All)
            _content.Children.Add(Toggle(L.T(plain), on.Contains(kind), v => { Change(_ => { on.Remove(kind); if (v) on.Add(kind); }); ShowOrder(); }, sign));
        _content.Children.Add(order);
        ShowOrder();

        void ShowOrder()
        {
            order.Children.Clear();
            if (on.Count < 2) return;
            var title = Ui.Words(L.T("Orden"), 15, weight: FontWeights.Medium);
            title.Margin = new Thickness(0, 14, 0, 8);
            order.Children.Add(title);
            var chips = new WrapPanel();
            for (var i = 0; i < on.Count; i++)
            {
                var (at, name) = (i, L.T(Widgets.All.First(w => w.Kind == on[i]).Name));
                void Shift(int by) { Change(_ => { var kind = on[at]; on.RemoveAt(at); on.Insert(at + by, kind); }); ShowOrder(); }
                var before = Ui.IconPress(Ui.LeftIcon, L.F($"Poner {name} antes"), () => Shift(-1), 28, 18);
                var after = Ui.IconPress(Ui.RightIcon, L.F($"Poner {name} después"), () => Shift(1), 28, 18);
                (before.IsEnabled, after.IsEnabled) = (at > 0, at < on.Count - 1);
                var words = Ui.Words(name, 14);
                (words.VerticalAlignment, words.Margin) = (VerticalAlignment.Center, new Thickness(3, 0, 3, 0));
                chips.Children.Add(new Border { CornerRadius = new CornerRadius(17), Padding = new Thickness(3), Margin = new Thickness(0, 0, 7, 7), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { before, words, after } } }.Paint(Border.BackgroundProperty, "GlassFill"));
            }
            order.Children.Add(chips);
        }

        Head(L.T("Estilo de la hora"), sign: Ui.ClockIcon);
        var clocks = new WrapPanel();
        var (ink, soft) = ((Brush)Resources["GlassInk"], (Brush)Resources["GlassSoft"]);
        foreach (var (style, plain) in Widgets.Clocks)
        {
            var name = L.T(plain);
            var chosen = (Bound.Clock ?? _hub.Settings.Clock.Style) == style;
            var clock = Widgets.Clock(_hub.Settings.Clock, style, DateTime.Now, ink, soft, 0.9, false);
            if (clock is TextBlock { FontSize: < 20 } text) (text.TextWrapping, text.TextAlignment, text.MaxWidth, text.FontSize) = (TextWrapping.Wrap, TextAlignment.Center, 110, 14);
            var card = new Border { Width = 124, Height = 84, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1.5), Child = new Viewbox { Child = clock, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(8) } };
            card.Paint(Border.BackgroundProperty, "GlassFill");
            if (chosen) card.Paint(Border.BorderBrushProperty, "GlassInk");
            var pick = Ui.Press(card, L.F($"Hora {name}"), () => Change(_ => Bound.Clock = style, rebuild: true), "TileButton");
            (pick.Margin, pick.ToolTip) = (new Thickness(0, 0, 9, 9), name);
            clocks.Children.Add(pick);
        }
        _content.Children.Add(clocks);
        var usual = Bound.Clock ?? _hub.Settings.Clock.Style;
        if (_hub.Settings.Docks.Any(d => (d.Clock ?? _hub.Settings.Clock.Style) != usual))
            _content.Children.Add(Quiet(L.T("Usar esta hora en todas las barras"), () => Change(s => { s.Clock.Style = usual; s.Docks.ForEach(d => d.Clock = null); }, rebuild: true)));
        _content.Children.Add(Toggle(L.T("Formato de 12 horas"), _hub.Settings.Clock.TwelveHour, v => Change(s => s.Clock.TwelveHour = v, rebuild: true)));

        var city = _hub.Settings.Weather.City;
        Head(L.T("Ciudad del clima"), city is null ? L.T("Escribe tu ciudad y elígela en la lista.") : L.F($"Ahora: {Named(city)}"), Ui.CloudIcon);
        var box = new TextBox { Style = Ui.Look("GlassBox") };
        AutomationProperties.SetName(box, L.T("Buscar ciudad"));
        var results = new StackPanel();
        var find = Ui.Press(L.T("Buscar"), L.T("Buscar ciudad"), () => _ = FindCityAsync(box, results));
        (find.Height, find.Padding, find.Margin) = (42, new Thickness(16, 0, 16, 0), new Thickness(8, 0, 0, 0));
        find.Paint(BackgroundProperty, "GlassFill2").Paint(ForegroundProperty, "GlassInk");
        DockPanel.SetDock(find, Dock.Right);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = FindCityAsync(box, results); };
        _content.Children.Add(new DockPanel { Children = { find, box } });
        _content.Children.Add(results);
        Head(L.T("Grados"), sign: Ui.DegreeIcon);
        _content.Children.Add(Row([("Celsius", false), ("Fahrenheit", true)], _hub.Settings.Weather.Fahrenheit, v => Change(s => s.Weather.Fahrenheit = v), L.T("Grados")));
        Reset(L.T("Restablecer esta barra"), L.T("Forma, hora y widgets de esta barra restablecidos"), d =>
        {
            var plain = new DockConfig { Id = d.Id };
            (d.Shape, d.Sign, d.Clock, d.Widgets) = (plain.Shape, plain.Sign, null, d.Id == "main" ? plain.Widgets : []);
        });
    }

    private static string Named(CityPlace city) => string.Join(", ", new[] { city.Name, city.Region, city.Country }.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct());

    private async Task FindCityAsync(TextBox box, StackPanel results)
    {
        if (box.Text.Trim() is not { Length: > 1 } text) return;
        results.Children.Clear();
        results.Children.Add(Ui.Words(L.T("Buscando…"), 14, "GlassSoft"));
        List<CityPlace>? cities = null;
        try { cities = await _desk.Pulse.Client.FindCityAsync(text); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { }
        results.Children.Clear();
        if (cities is not { Count: > 0 }) { results.Children.Add(Ui.Words(cities is null ? L.T("No se pudo conectar. Inténtalo de nuevo.") : L.T("No apareció esa ciudad. Revisa cómo está escrita."), 14, "GlassSoft")); return; }
        foreach (var city in cities)
        {
            var row = Quiet(Named(city), () => Change(s =>
            {
                s.Weather.City = city;
                if (s.Docks.All(d => !d.Widgets.Contains(WidgetKind.Weather))) Bound.Widgets.Add(WidgetKind.Weather);
            }, rebuild: true));
            (row.HorizontalAlignment, row.HorizontalContentAlignment, row.Margin) = (HorizontalAlignment.Stretch, HorizontalAlignment.Left, new Thickness(0, 6, 0, 0));
            results.Children.Add(row);
        }
    }

    private void GlassPage()
    {
        var look = _hub.Settings.Glass;
        Head(L.T("Estilo"), sign: Ui.DropIcon);
        _content.Children.Add(Row([(L.T("Cristalino"), "claro"), (L.T("Prisma"), "prisma"), (L.T("Niebla"), "niebla"), (L.T("Humo"), "humo"), (L.T("Sólido"), "solido")], look.Style, v =>
        {
            var before = look.Copy();
            Change(s => s.Glass.Apply(v), rebuild: true);
            // Going from one style to another loses nothing; what was set by hand would be lost.
            if (!before.Untouched) _hub.Undoable(L.T("El estilo cambió los ajustes que hiciste a mano"), () => Change(s => s.Glass = before, rebuild: true));
        }, L.T("Estilo"), 13.5));
        var about = Ui.Words(look.Style switch
        {
            "claro" => L.T("Vidrio limpio: se ve tu fondo tal cual, también si se mueve, y el borde lo curva."),
            "prisma" => L.T("Como una lente gruesa: el borde dobla mucho y separa los colores."),
            "niebla" => L.T("Vidrio esmerilado: blanquecino y difuso."),
            "humo" => L.T("Vidrio oscuro que deja entrever el fondo."),
            _ => L.T("Un color liso, sin transparencia."),
        }, 13.5, "GlassSoft");
        about.Margin = new Thickness(2, 8, 0, 0);
        _content.Children.Add(about);
        if (_hub.Settings.Docks.Any(d => d.OnTop))
        {
            var fog = Ui.Words(L.T("Los hubs siempre visibles usan Niebla en lugar de un vidrio transparente, para que se lean sobre tus ventanas."), 13.5, "GlassSoft");
            var front = new DockPanel { Margin = new Thickness(2, 8, 0, 0), Children = { Small(Ui.FrontIcon), fog }, Visibility = look.TooClear ? Visibility.Visible : Visibility.Collapsed };
            _content.Children.Add(front);
        }
        // Only worth saying where it happens: with a still wallpaper it costs nothing.
        var cost = new DockPanel { Margin = new Thickness(2, 8, 0, 0), Children = { Small(Ui.ChipIcon), Ui.Words(L.T("Con tu fondo animado, el borde se mueve con él y usa algo más de procesador. Niebla, Humo y Sólido casi no gastan."), 13.5, "GlassSoft") } };
        void ShowCost() => cost.Visibility = _hub.Settings.Glass.Follows && Wallpaper.Source() != 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowCost();
        _content.Children.Add(cost);
        _content.Children.Add(Toggle(L.T("Vidrio vivo sobre tus ventanas"), _hub.Settings.GlassOverWindows, v => Change(s => s.GlassOverWindows = v)));
        var windows = Ui.Words(L.T("Encima de otro programa, el vidrio lo curva y lo desenfoca al momento. Usa algo de procesador solo mientras está encima; si lo apagas, ahí muestra tu fondo de pantalla."), 13.5, "GlassSoft");
        windows.Margin = new Thickness(2, 0, 0, 0);
        _content.Children.Add(windows);
        Range(L.T("Transparencia"), 100 - look.Tint, 0, 100, " %", v => { Change(s => s.Glass.Tint = 100 - v); ShowCost(); }, Ui.SeeIcon);
        Range(L.T("Brillo"), look.Bright, 0, 100, " %", v => Change(s => s.Glass.Bright = v), Ui.SunIcon);
        Range(L.T("Desenfoque"), look.Blur, 0, 40, " px", v => { Change(s => s.Glass.Blur = v); ShowCost(); }, Ui.BlurIcon);
        Range(L.T("Curvatura del borde"), look.Refraction, 0, 100, " %", v => { Change(s => s.Glass.Refraction = v); ShowCost(); }, Ui.BendIcon);
        Range(L.T("Arcoíris del borde"), look.Prism, 0, 100, " %", v => Change(s => s.Glass.Prism = v), Ui.PrismIcon);
        Range(L.T("Luz del borde"), look.Rim, 0, 120, " %", v => Change(s => s.Glass.Rim = v), Ui.RimIcon);
        Range(L.T("Sombra"), look.Shadow, 0, 100, " %", v => Change(s => s.Glass.Shadow = v), Ui.ShadeIcon);
        Range(L.T("Redondez"), look.Round, 20, 100, " %", v => Change(s => s.Glass.Round = v), Ui.RoundIcon);
        Head(L.T("Movimiento"), _hub.Settings.Animations ? null : L.T("Las animaciones están apagadas en Configuración."), Ui.FlowIcon);
        _content.Children.Add(Row([(L.T("Sereno"), GlassMotion.Calm), (L.T("Líquido"), GlassMotion.Liquid), (L.T("Elástico"), GlassMotion.Elastic)], look.Motion, v => Change(s => s.Glass.Motion = v), L.T("Movimiento")));
        Head(L.T("Color"), look.Tint < 10 ? L.T("Se nota al bajar la transparencia.") : look.Color == GlassColor.Wallpaper ? L.T("Toma el tono de tu fondo de pantalla.") : null, Ui.PaletteIcon);
        _content.Children.Add(Row([(L.T("Del fondo"), GlassColor.Wallpaper), (L.T("Neutro"), GlassColor.Neutral), (L.T("Propio"), GlassColor.Custom)], look.Color, v => Change(s => { if (v == GlassColor.Custom) s.Glass.Dye(); else s.Glass.Color = v; }, rebuild: true), L.T("Color")));
        if (look.Color == GlassColor.Custom)
        {
            var swatches = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var hex in new[] { "#101114", "#2B3A55", "#7FA7D9", "#1F4D46", "#8FBFA6", "#6B2E3C", "#D98C7F", "#5A4A7D", "#C9B28A", "#F2F3F5" })
            {
                var chosen = string.Equals(look.Custom, hex, StringComparison.OrdinalIgnoreCase);
                var dot = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Ui.Brush((Color)ColorConverter.ConvertFromString(hex)), BorderThickness = new Thickness(chosen ? 3 : 1) };
                dot.Paint(Border.BorderBrushProperty, chosen ? "GlassInk" : "GlassFill2");
                var pick = Ui.Press(dot, L.F($"Color {hex}"), () => Change(s => s.Glass.Dye(hex), rebuild: true), "TileButton");
                pick.Margin = new Thickness(0, 0, 7, 0);
                swatches.Children.Add(pick);
            }
            _content.Children.Add(swatches);
            var own = Desk.Parse(look.Custom) ?? Colors.Gray;
            TextBox box = null!;
            var field = new ColorField(own, c => { box.Text = Hex(c); }, Build) { Margin = new Thickness(0, 14, 0, 0) };
            _content.Children.Add(field);
            box = new TextBox { Text = look.Custom, Style = Ui.Look("GlassBox"), Width = 130, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 7 };
            AutomationProperties.SetName(box, L.T("Color en hexadecimal"));
            box.TextChanged += (_, _) =>
            {
                if (box.Text.Length != 7 || box.Text[0] != '#' || !int.TryParse(box.Text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return;
                Change(s => s.Glass.Dye(box.Text));
                if (box.IsKeyboardFocused && Desk.Parse(box.Text) is { } typed) field.Set(typed);
            };
            var drop = Ui.IconPress(Ui.DropperIcon, L.T("Tomar un color de la pantalla"), PickFromScreen, 42, 22);
            drop.Margin = new Thickness(8, 0, 0, 0);
            drop.Paint(BackgroundProperty, "GlassFill");
            _content.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0), Children = { box, drop } });
        }
        _content.Children.Add(Quiet(L.T("Restablecer el cristal"), () =>
        {
            var before = _hub.Settings.Glass;
            Change(s => s.Glass = new GlassConfig(), rebuild: true);
            _hub.Undoable(L.T("Cristal restablecido"), () => Change(s => s.Glass = before, rebuild: true));
        }, Ui.UndoIcon));
    }

    private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>The panel steps aside meanwhile, in case the colour is behind it.</summary>
    private void PickFromScreen()
    {
        Hide();
        Dropper.Pick(found =>
        {
            Show();
            Activate();
            if (found is { } c) Change(s => s.Glass.Dye(Hex(c)), rebuild: true);
        });
    }

    private void Sections()
    {
        Head(L.T("Cómo se ven las pestañas"), sign: Ui.TabsIcon);
        _content.Children.Add(Row([(L.T("Nombres"), SignLook.Name), (L.T("Iconos"), SignLook.Icon), (L.T("Ambos"), SignLook.Both)], _hub.Settings.TabLook, v => Change(s => s.TabLook = v), L.T("Pestañas con")));
        var all = _hub.Settings.Sections.ToList();
        Head(L.T("Dentro del hub"), L.T("Se abren juntas, como pestañas de la misma barra. El menú ⋯ de cada una tiene su orden y sus opciones."), Ui.GridIcon);
        foreach (var section in all.Where(x => x.DockId == "main")) Line(section);
        Button added = null!;
        added = Quiet(L.T("Nueva pestaña"), () =>
        {
            var menu = Ui.Menu();
            Menus.Kinds(menu, (kind, name) => { _hub.EditLayout(s => Layout.AddSection(s, name, kind: kind)); Build(); });
            menu.Pop(added);
        });
        _content.Children.Add(added);
        var apart = all.Where(x => x.DockId != "main").ToList();
        Head(L.T("Aparte, en su propia barra"), apart.Count > 0 ? L.T("Cada una está sola en el escritorio, con su lugar y su aspecto. También puedes sacar una arrastrándola fuera del hub.") : L.T("Ninguna todavía. Saca una del hub para tenerla sola en el escritorio."), Ui.BarIcon);
        foreach (var section in apart) Line(section);
        foreach (var error in _hub.ItemErrors.Take(4)) { var words = Ui.Words(error, 13.5, "GlassSoft"); words.Margin = new Thickness(0, 10, 0, 0); _content.Children.Add(words); }

        void Line(HubSection section)
        {
            var box = new TextBox { Text = section.Name, Style = Ui.Look("GlassBox") };
            AutomationProperties.SetName(box, L.T("Nombre de la pestaña"));
            void Rename()
            {
                if (box.Text.Trim() is { Length: > 0 } name && name != section.Name) _hub.EditLayout(_ => section.Name = name);
                else box.Text = section.Name;
            }
            box.LostKeyboardFocus += (_, _) => Rename();
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Rename(); };
            var visible = Toggle("", section.Visible, v =>
            {
                if (!v && _hub.Settings.Sections.Count(s => s.Visible) == 1) { Build(); return; }
                _hub.EditLayout(_ => section.Visible = v);
            });
            AutomationProperties.SetName(visible, L.F($"Mostrar {section.Name}"));
            visible.Margin = new Thickness(10, 0, 0, 0);
            var up = Ui.IconPress(Ui.UpIcon, L.T("Mover antes"), () => { _hub.EditLayout(s => Menus.Step(s, section, -1)); Build(); });
            var down = Ui.IconPress(Ui.DownIcon, L.T("Mover después"), () => { _hub.EditLayout(s => Menus.Step(s, section, 1)); Build(); });
            Button more = null!;
            more = Ui.IconPress(Ui.MoreIcon, L.F($"Más opciones de {section.Name}"), () =>
            {
                var menu = Menus.Section(_desk, section);
                menu.Closed += (_, _) => Dispatcher.BeginInvoke(Build);
                menu.Pop(more);
            });
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            var alone = section.DockId != "main";
            foreach (var e in alone ? new FrameworkElement[] { visible, more } : [visible, more, down, up]) { DockPanel.SetDock(e, Dock.Right); row.Children.Add(e); }
            var sign = Ui.Icon(Signs.For(section), 22, 1.5).Paint(System.Windows.Documents.TextElement.ForegroundProperty, "GlassSoft");
            sign.Margin = new Thickness(2, 0, 10, 0);
            row.Children.Add(sign);
            row.Children.Add(box);
            _content.Children.Add(row);

            var move = Tiny(alone ? L.T("Meter en el hub") : L.T("Sacar del hub"), section, () => { Menus.Place(_hub, section, !alone); Build(); });
            move.IsEnabled = Menus.CanLeave(_hub, section);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 0, 8), Children = { move } };
            if (alone) actions.Children.Add(Tiny(L.T("Lugar y tamaño"), section, () => { _scroller.ScrollToTop(); Go(section.DockId, "lugar"); }));
            _content.Children.Add(actions);
        }

        static Button Tiny(string text, HubSection section, Action click)
        {
            var button = Ui.Press(text, $"{text}: {section.Name}", click);
            (button.Height, button.Padding, button.FontSize) = (28, new Thickness(10, 0, 10, 0), 13.5);
            return button.Paint(ForegroundProperty, "GlassSoft");
        }
    }
}
