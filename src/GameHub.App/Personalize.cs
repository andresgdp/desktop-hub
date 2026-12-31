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

/// <summary>Every choice about the bars. Each change shows at once on the desktop; nothing has to be saved.</summary>
public sealed class Personalize : GlassDialog
{
    private static readonly (string Id, string Name)[] Pages = [("lugar", "Lugar"), ("barra", "Barra"), ("cristal", "Cristal"), ("pestanas", "Pestañas"), ("uso", "Uso")];
    private readonly Desk _desk;
    private readonly Hub _hub;
    private readonly StackPanel _content = new();
    private readonly ContentControl _tabs = new() { Focusable = false };
    private readonly ScrollViewer _scroller;
    private readonly BitmapSourceHolder _screen = new();
    private string _dockId, _page;
    private int _group;

    private sealed class BitmapSourceHolder { public ImageSource? Image; }

    public Personalize(Desk desk, string dockId, string page) : base(desk, L.T("Personalizar"), 470, 780)
    {
        (_desk, _hub, _dockId, _page) = (desk, desk.Hub, dockId, page);
        _scroller = Scroller(_content);
        _scroller.Margin = new Thickness(0, 18, -14, 0);
        DockPanel.SetDock(_tabs, Dock.Top);
        Body.Children.Add(new DockPanel { Children = { _tabs, _scroller } });
        // On the side where it does not cover the bar being changed.
        var area = SystemParameters.WorkArea;
        var edge = Bound.Edge;
        if (edge is DockEdge.Bottom or DockEdge.Top) Left = Bound.Align == 2 ? area.Left + 40 : area.Right - Width - 40;
        else if (edge == DockEdge.Left) Left = area.Right - Width - 40;
        else Left = area.Left + 40;
        Build();
        _ = ShowScreenAsync();
    }

    public string DockId => _dockId;
    private DockConfig Bound => _hub.Settings.Docks.FirstOrDefault(d => d.Id == _dockId) ?? _hub.Settings.Docks[0];

    public void Go(string dockId, string page)
    {
        (_dockId, _page) = (dockId, page);
        Build();
    }

    private async Task ShowScreenAsync()
    {
        _screen.Image = (await Desk.ShootAsync(new Rect(0, 0, 1, 1))).Small();
        if (_page == "lugar") Build();
    }

    private void Change(Action<HubSettings> change, bool rebuild = false)
    {
        _hub.ChangeSettings(change);
        if (rebuild) Build();
    }

    private void Build()
    {
        _tabs.Content = Row(Pages.Select(p => (L.T(p.Name), p.Id)), _page, id => { _page = id; _scroller.ScrollToTop(); Build(); }, L.T("Apartado"), 13.5);
        _content.Children.Clear();
        if (_hub.Settings.Docks.All(d => d.Id != _dockId)) _dockId = "main";
        switch (_page)
        {
            case "lugar": Place(); break;
            case "barra": Bar(); break;
            case "cristal": GlassPage(); break;
            case "pestanas": Sections(); break;
            default: Use(); break;
        }
    }

    // ---- Pieces ----

    private void Head(string text, string? help = null)
    {
        var title = Ui.Words(text, 15, weight: FontWeights.Medium);
        title.Margin = new Thickness(0, _content.Children.Count == 0 ? 0 : 20, 0, help is null ? 8 : 2);
        _content.Children.Add(title);
        if (help is null) return;
        var words = Ui.Words(help, 13.5, "GlassSoft");
        words.Margin = new Thickness(0, 0, 0, 8);
        _content.Children.Add(words);
    }

    private Border Row<T>(IEnumerable<(string Name, T Value)> options, T current, Action<T> chosen, string label, double size = 14.5, int columns = 0)
    {
        var grid = columns > 0 ? new UniformGrid { Columns = columns } : new UniformGrid { Rows = 1 };
        var group = "g" + _group++;
        foreach (var (name, value) in options)
        {
            var option = new RadioButton { Content = name, GroupName = group, Style = Ui.Look("Segment"), FontSize = size, IsChecked = EqualityComparer<T>.Default.Equals(value, current) };
            AutomationProperties.SetName(option, $"{label}: {name}");
            option.Click += (_, _) => chosen(value);
            grid.Children.Add(option);
        }
        return new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(3), Child = grid }.Paint(Border.BackgroundProperty, "GlassFill");
    }

    private void Range(string label, double value, double from, double to, string unit, Action<double> changed, double step = 1)
    {
        var shown = Ui.Words($"{value:0}{unit}", 14.5, "GlassSoft");
        DockPanel.SetDock(shown, Dock.Right);
        var slider = new Slider { Minimum = from, Maximum = to, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = Math.Max(step, (to - from) / 10) };
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, e) => { shown.Text = $"{e.NewValue:0}{unit}"; changed(e.NewValue); };
        _content.Children.Add(new DockPanel { Margin = new Thickness(0, _content.Children.Count == 0 ? 0 : 16, 0, 3), Children = { shown, Ui.Words(label, 15, weight: FontWeights.Medium) } });
        _content.Children.Add(slider);
    }

    private CheckBox Toggle(string label, bool value, Action<bool> changed)
    {
        var box = new CheckBox { Content = label, IsChecked = value, Style = Ui.Look("Switch") };
        box.Click += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    private static Button Quiet(string text, Action click)
    {
        var button = Ui.Press(text, text, click);
        (button.Height, button.Padding, button.HorizontalAlignment, button.Margin) = (40, new Thickness(16, 0, 16, 0), HorizontalAlignment.Left, new Thickness(0, 10, 0, 0));
        return button.Paint(BackgroundProperty, "GlassFill");
    }

    /// <summary>With several bars, says which one is being changed.</summary>
    private void WhichBar()
    {
        if (_hub.Settings.Docks.Count < 2) return;
        Head(L.T("Qué barra"));
        _content.Children.Add(Row(_hub.Settings.Docks.Select(d => (d.Id == "main" ? "Hub" : _hub.Section(d.Id)?.Name ?? L.T("Otra"), d.Id)), _dockId, id => { _dockId = id; Build(); }, L.T("Barra")));
    }

    // ---- Pages ----

    private void Place()
    {
        WhichBar();
        Head(L.T("Dónde va en la pantalla"));
        var screen = new Canvas { Width = 400, Height = 225 };
        var back = new Border { Width = 400, Height = 225, CornerRadius = new CornerRadius(14), Background = _screen.Image is null ? Brushes.Black : new ImageBrush(_screen.Image) { Stretch = Stretch.UniformToFill }, BorderThickness = new Thickness(1) };
        back.Paint(Border.BorderBrushProperty, "GlassFill2");
        screen.Children.Add(back);
        foreach (var edge in Enum.GetValues<DockEdge>())
            for (var align = 0; align < 3; align++)
            {
                var side = edge is DockEdge.Left or DockEdge.Right;
                double[] across = [70, 200, 330], down = [55, 112, 170];
                var center = edge switch { DockEdge.Top => new Point(across[align], 20), DockEdge.Bottom => new Point(across[align], 205), DockEdge.Left => new Point(20, down[align]), _ => new Point(380, down[align]) };
                var chosen = Bound.Edge == edge && Bound.Align == align;
                var mark = new Border { Width = side ? 8 : 44, Height = side ? 34 : 8, CornerRadius = new CornerRadius(4), Background = Ui.Brush(chosen ? Colors.White : Color.FromArgb(0x60, 255, 255, 255)), BorderBrush = Ui.Brush(Color.FromArgb(0x70, 0, 0, 0)), BorderThickness = new Thickness(chosen ? 0 : 1) };
                var name = (edge switch { DockEdge.Top => L.T("Arriba"), DockEdge.Bottom => L.T("Abajo"), DockEdge.Left => L.T("Izquierda"), _ => L.T("Derecha") }) + ", " + (side ? new[] { L.T("arriba"), L.T("al centro"), L.T("abajo") } : [L.T("a la izquierda"), L.T("al centro"), L.T("a la derecha")])[align];
                var (e, a) = (edge, align);
                var spot = Ui.Press(mark, name + (chosen ? L.T(" (actual)") : ""), () => Change(_ => (Bound.Edge, Bound.Align) = (e, a), rebuild: true), "TileButton");
                (spot.Width, spot.Height, spot.ToolTip) = (side ? 34 : 70, side ? 50 : 34, name);
                mark.HorizontalAlignment = HorizontalAlignment.Center;
                Canvas.SetLeft(spot, center.X - spot.Width / 2);
                Canvas.SetTop(spot, center.Y - spot.Height / 2);
                screen.Children.Add(spot);
            }
        _content.Children.Add(new Viewbox { Child = screen, Stretch = Stretch.Uniform });
        Range(L.T("Tamaño"), Bound.Size, 60, 150, " %", v => Change(_ => Bound.Size = v));
        Range(L.T("Distancia al borde"), Bound.Gap, 0, 120, " px", v => Change(_ => Bound.Gap = v));
        Head(L.T("Forma en reposo"));
        _content.Children.Add(Row([(L.T("Barra"), DockShape.Bar), (L.T("Gota"), DockShape.Drop), (L.T("Línea"), DockShape.Line)], Bound.Shape, v => Change(_ => Bound.Shape = v), L.T("Forma")));
        Head(L.T("Tamaño al abrirse"));
        Range(L.T("Elementos a lo largo"), _hub.Settings.Columns, 4, 14, "", v => Change(s => s.Columns = (int)v));
        Range(L.T("Filas"), _hub.Settings.Rows, 1, 4, "", v => Change(s => s.Rows = (int)v));
    }

    private void Bar()
    {
        WhichBar();
        if (Bound.Id != "main" && _hub.Section(Bound.Id) is { } own)
        {
            Head(L.T("Cómo se presenta"));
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
        Head(L.T("Al abrirse"));
        _content.Children.Add(Toggle(L.T("Mantener abierta"), Bound.Pinned is not null, v => Change(s => Bound.Pinned = v ? s.Sections.FirstOrDefault(x => x.Visible && x.DockId == Bound.Id)?.Id : null)));
        _content.Children.Add(Ui.Words(L.T("Para fijar una pestaña concreta, usa la chincheta de la barra abierta. Una vez fijada, cambia su tamaño arrastrando los bordes; doble clic en un borde lo restablece."), 13.5, "GlassSoft"));
        Head(Bound.Id == "main" ? L.T("Qué se ve en reposo") : L.T("Qué más se ve en reposo"), Bound.Shape switch { DockShape.Line => L.T("Con la forma de línea no se muestra nada."), DockShape.Drop => L.T("En la gota cabe solo el primero."), _ => null });
        var on = Bound.Widgets;
        foreach (var (kind, plain) in Widgets.All.OrderBy(w => on.Contains(w.Kind) ? on.IndexOf(w.Kind) : 100))
        {
            var name = L.T(plain);
            var at = on.IndexOf(kind);
            var toggle = Toggle(name, at >= 0, v => Change(_ => { if (v) Bound.Widgets.Add(kind); else Bound.Widgets.Remove(kind); }, rebuild: true));
            if (at < 0) { _content.Children.Add(toggle); continue; }
            void Shift(int by) => Change(_ => { Bound.Widgets.RemoveAt(at); Bound.Widgets.Insert(at + by, kind); }, rebuild: true);
            var up = Ui.IconPress(Ui.UpIcon, L.F($"Poner {name} antes"), () => Shift(-1));
            var down = Ui.IconPress(Ui.DownIcon, L.F($"Poner {name} después"), () => Shift(1));
            (up.IsEnabled, down.IsEnabled) = (at > 0, at < on.Count - 1);
            down.Margin = new Thickness(0, 0, 12, 0);
            foreach (var b in new[] { down, up }) DockPanel.SetDock(b, Dock.Right);
            DockPanel.SetDock(toggle, Dock.Right);
            var label = Ui.Words(name, 15, weight: FontWeights.Medium);
            label.VerticalAlignment = VerticalAlignment.Center;
            toggle.Content = null;
            AutomationProperties.SetName(toggle, name);
            _content.Children.Add(new DockPanel { Children = { toggle, down, up, label } });
        }

        Head(L.T("Estilo de la hora"));
        var clocks = new WrapPanel();
        var (ink, soft) = ((Brush)Resources["GlassInk"], (Brush)Resources["GlassSoft"]);
        foreach (var (style, plain) in Widgets.Clocks)
        {
            var name = L.T(plain);
            var chosen = _hub.Settings.Clock.Style == style;
            var words = Ui.Words(name, 12.5, chosen ? "GlassInk" : "GlassSoft");
            (words.HorizontalAlignment, words.Margin) = (HorizontalAlignment.Center, new Thickness(0, 0, 0, 8));
            DockPanel.SetDock(words, Dock.Bottom);
            var clock = Widgets.Clock(_hub.Settings.Clock, style, DateTime.Now, ink, soft, 0.9, false);
            if (clock is TextBlock { FontSize: < 20 } text) (text.TextWrapping, text.TextAlignment, text.MaxWidth, text.FontSize) = (TextWrapping.Wrap, TextAlignment.Center, 110, 14);
            var card = new Border { Width = 124, Height = 96, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1.5), Child = new DockPanel { Children = { words, clock } } };
            card.Paint(Border.BackgroundProperty, "GlassFill");
            if (chosen) card.Paint(Border.BorderBrushProperty, "GlassInk");
            var pick = Ui.Press(card, L.F($"Hora {name}"), () => Change(s => s.Clock.Style = style, rebuild: true), "TileButton");
            pick.Margin = new Thickness(0, 0, 9, 9);
            clocks.Children.Add(pick);
        }
        _content.Children.Add(clocks);
        _content.Children.Add(Toggle(L.T("Formato de 12 horas"), _hub.Settings.Clock.TwelveHour, v => Change(s => s.Clock.TwelveHour = v, rebuild: true)));

        var city = _hub.Settings.Weather.City;
        Head(L.T("Ciudad del clima"), city is null ? L.T("Escribe tu ciudad y elígela en la lista.") : L.F($"Ahora: {Named(city)}"));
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
        Head(L.T("Grados"));
        _content.Children.Add(Row([("Celsius", false), ("Fahrenheit", true)], _hub.Settings.Weather.Fahrenheit, v => Change(s => s.Weather.Fahrenheit = v), L.T("Grados")));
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
        Head(L.T("Estilo"));
        _content.Children.Add(Row([(L.T("Claro"), "claro"), (L.T("Prisma"), "prisma"), (L.T("Niebla"), "niebla"), (L.T("Humo"), "humo"), (L.T("Sólido"), "solido")], look.Style, v => Change(s => s.Glass.Apply(v), rebuild: true), L.T("Estilo"), 13.5));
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
        Range(L.T("Transparencia"), 100 - look.Tint, 0, 100, " %", v => Change(s => s.Glass.Tint = 100 - v));
        Range(L.T("Brillo"), look.Bright, 0, 100, " %", v => Change(s => s.Glass.Bright = v));
        Range(L.T("Desenfoque"), look.Blur, 0, 40, " px", v => Change(s => s.Glass.Blur = v));
        Range(L.T("Curvatura del borde"), look.Refraction, 0, 100, " %", v => Change(s => s.Glass.Refraction = v));
        Range(L.T("Arcoíris del borde"), look.Prism, 0, 100, " %", v => Change(s => s.Glass.Prism = v));
        Range(L.T("Luz del borde"), look.Rim, 0, 120, " %", v => Change(s => s.Glass.Rim = v));
        Range(L.T("Sombra"), look.Shadow, 0, 100, " %", v => Change(s => s.Glass.Shadow = v));
        Range(L.T("Redondez"), look.Round, 20, 100, " %", v => Change(s => s.Glass.Round = v));
        Head(L.T("Movimiento"), _hub.Settings.Animations ? null : L.T("Las animaciones están apagadas en Uso."));
        _content.Children.Add(Row([(L.T("Sereno"), GlassMotion.Calm), (L.T("Líquido"), GlassMotion.Liquid), (L.T("Elástico"), GlassMotion.Elastic)], look.Motion, v => Change(s => s.Glass.Motion = v), L.T("Movimiento")));
        Head(L.T("Color"), look.Tint < 10 ? L.T("Se nota al bajar la transparencia.") : look.Color == GlassColor.Wallpaper ? L.T("Toma el tono de tu fondo de pantalla.") : null);
        _content.Children.Add(Row([(L.T("Del fondo"), GlassColor.Wallpaper), (L.T("Neutro"), GlassColor.Neutral), (L.T("Propio"), GlassColor.Custom)], look.Color, v => Change(s => s.Glass.Color = v, rebuild: true), L.T("Color")));
        if (look.Color == GlassColor.Custom)
        {
            var swatches = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var hex in new[] { "#101114", "#2B3A55", "#7FA7D9", "#1F4D46", "#8FBFA6", "#6B2E3C", "#D98C7F", "#5A4A7D", "#C9B28A", "#F2F3F5" })
            {
                var chosen = string.Equals(look.Custom, hex, StringComparison.OrdinalIgnoreCase);
                var dot = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Ui.Brush((Color)ColorConverter.ConvertFromString(hex)), BorderThickness = new Thickness(chosen ? 3 : 1) };
                dot.Paint(Border.BorderBrushProperty, chosen ? "GlassInk" : "GlassFill2");
                var pick = Ui.Press(dot, L.F($"Color {hex}"), () => Change(s => s.Glass.Custom = hex, rebuild: true), "TileButton");
                pick.Margin = new Thickness(0, 0, 7, 0);
                swatches.Children.Add(pick);
            }
            _content.Children.Add(swatches);
            var box = new TextBox { Text = look.Custom, Style = Ui.Look("GlassBox"), Width = 130, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0), MaxLength = 7 };
            AutomationProperties.SetName(box, L.T("Color en hexadecimal"));
            box.TextChanged += (_, _) =>
            {
                if (box.Text.Length == 7 && box.Text[0] == '#' && int.TryParse(box.Text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) Change(s => s.Glass.Custom = box.Text);
            };
            _content.Children.Add(box);
        }
    }

    private void Sections()
    {
        Head(L.T("Cómo se ven las pestañas"));
        _content.Children.Add(Row([(L.T("Nombres"), SignLook.Name), (L.T("Iconos"), SignLook.Icon), (L.T("Ambos"), SignLook.Both)], _hub.Settings.TabLook, v => Change(s => s.TabLook = v), L.T("Pestañas con")));
        var all = _hub.Settings.Sections.ToList();
        Head(L.T("Dentro del hub"), L.T("Se abren juntas, como pestañas de la misma barra. El menú ⋯ de cada una tiene su orden y sus opciones."));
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
        Head(L.T("Aparte, en su propia barra"), apart.Count > 0 ? L.T("Cada una está sola en el escritorio, con su lugar y su aspecto.") : L.T("Ninguna todavía. Saca una del hub para tenerla sola en el escritorio."));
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

            var move = Small(alone ? L.T("Meter en el hub") : L.T("Sacar del hub"), section, () => { Menus.Place(_hub, section, !alone); Build(); });
            move.IsEnabled = Menus.CanLeave(_hub, section);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 0, 8), Children = { move } };
            if (alone) actions.Children.Add(Small(L.T("Lugar y tamaño"), section, () => { _scroller.ScrollToTop(); Go(section.DockId, "lugar"); }));
            _content.Children.Add(actions);
        }

        static Button Small(string text, HubSection section, Action click)
        {
            var button = Ui.Press(text, $"{text}: {section.Name}", click);
            (button.Height, button.Padding, button.FontSize) = (28, new Thickness(10, 0, 10, 0), 13.5);
            return button.Paint(ForegroundProperty, "GlassSoft");
        }
    }

    private void Use()
    {
        var s = _hub.Settings;
        Head(L.T("Cómo se abre"));
        _content.Children.Add(Row([(L.T("Al pasar el cursor"), false), (L.T("Con un clic"), true)], s.OpenOnClick, v => Change(x => x.OpenOnClick = v), L.T("Cómo se abre")));
        Head(L.T("Idioma"));
        _content.Children.Add(Row(L.All.Select(l => (l.Name, l.Code)).Prepend((L.T("El de Windows"), L.Auto)), s.Language ?? L.Code, _desk.Speak, L.T("Idioma"), 14, 3));
        Head(L.T("General"));
        _content.Children.Add(Toggle(L.T("Abrir con Windows"), _hub.StartsWithWindows, v => _hub.StartsWithWindows = v));
        _content.Children.Add(Toggle(L.T("Animaciones"), s.Animations, v => Change(x => x.Animations = v)));
        _content.Children.Add(Toggle(L.T("Buscar carátulas que falten en internet"), s.AutoCovers, v => { Change(x => x.AutoCovers = v); if (v) _ = _hub.CompleteCoversAsync(); }));
        var note = Ui.Words(L.T("Solo se envía el título del juego a las tiendas de Steam y Microsoft."), 13.5, "GlassSoft");
        _content.Children.Add(note);
        Head(L.T("Atajos"));
        _content.Children.Add(Ui.Words((Desk.SearchKeyWorks ? L.T("Ctrl + Alt + Espacio: buscar en todo") : L.T("Ctrl + Alt + Espacio lo usa otro programa")) + "\n" + (Desk.LibraryKeyWorks ? L.T("Ctrl + Alt + G: biblioteca de juegos") : L.T("Ctrl + Alt + G lo usa otro programa")), 14.5, "GlassSoft"));
        Head(L.T("Más"));
        _content.Children.Add(Quiet(L.T("Repetir la guía de inicio"), () => { Close(); _desk.Welcome(); }));
        _content.Children.Add(Quiet(L.T("Abrir la biblioteca de juegos"), () => { Close(); _desk.OpenLibrary(); }));
        _content.Children.Add(Quiet(L.T("Restablecer el aspecto"), () => Ask.Confirm(_desk, L.T("¿Restablecer el aspecto?"), L.T("Vuelven el lugar, el cristal y los widgets del principio. Tus pestañas y juegos se conservan."), L.T("Restablecer"), () =>
        {
            Change(x =>
            {
                (x.Glass, x.Clock, x.Columns, x.Rows, x.OpenOnClick, x.Animations) = (new GlassConfig(), new ClockConfig(), 9, 2, false, true);
                var i = x.Docks.FindIndex(d => d.Id == "main");
                x.Docks[i] = new DockConfig { Id = "main" };
            }, rebuild: true);
        })));
        _content.Children.Add(Quiet(L.T("Cerrar Desktop Hub"), Application.Current.Shutdown));
    }
}
