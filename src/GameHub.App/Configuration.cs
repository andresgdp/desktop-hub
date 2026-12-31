using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GameHub.Core;

namespace GameHub.App;

/// <summary>A window with a column of choices, and the pieces they are made of.</summary>
public abstract class OptionsDialog : GlassDialog
{
    protected readonly StackPanel _content = new();
    protected readonly ScrollViewer _scroller;
    private int _group;

    protected OptionsDialog(Desk desk, string title, double width, double height) : base(desk, title, width, height) => _scroller = Scroller(_content);

    /// <summary>The drawing that goes before a label.</summary>
    protected static FrameworkElement Small(string sign)
    {
        var drawing = Ui.Icon(sign, 19, 1.4).Paint(System.Windows.Documents.TextElement.ForegroundProperty, "GlassSoft");
        (drawing.Margin, drawing.VerticalAlignment) = (new Thickness(0, 0, 9, 0), VerticalAlignment.Center);
        DockPanel.SetDock(drawing, Dock.Left);
        return drawing;
    }

    protected void Head(string text, string? help = null, string? sign = null)
    {
        var title = new DockPanel();
        if (sign is not null) title.Children.Add(Small(sign));
        title.Children.Add(Ui.Words(text, 15, weight: FontWeights.Medium));
        title.Margin = new Thickness(0, _content.Children.Count == 0 ? 0 : 20, 0, help is null ? 8 : 2);
        _content.Children.Add(title);
        if (help is null) return;
        var words = Ui.Words(help, 13.5, "GlassSoft");
        words.Margin = new Thickness(0, 0, 0, 8);
        _content.Children.Add(words);
    }

    protected Border Row<T>(IEnumerable<(string Name, T Value)> options, T current, Action<T> chosen, string label, double size = 14.5, int columns = 0, IReadOnlyList<string>? signs = null)
    {
        var at = 0;
        var grid = columns > 0 ? new UniformGrid { Columns = columns } : new UniformGrid { Rows = 1 };
        var group = "g" + _group++;
        foreach (var (name, value) in options)
        {
            var option = new RadioButton { Content = name, GroupName = group, Style = Ui.Look("Segment"), FontSize = size, IsChecked = EqualityComparer<T>.Default.Equals(value, current) };
            AutomationProperties.SetName(option, $"{label}: {name}");
            if (signs is not null)
            {
                var drawing = Ui.Icon(signs[at++], 17, 1.4);
                drawing.Margin = new Thickness(0, 0, 6, 0);
                option.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { drawing, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center } } };
            }
            option.Checked += (_, _) => { Sounds.Play(Cue.Tick); chosen(value); }; // Not the click: a screen reader chooses without one.
            grid.Children.Add(option);
        }
        return new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(3), Child = grid }.Paint(Border.BackgroundProperty, "GlassFill");
    }

    protected CheckBox Toggle(string label, bool value, Action<bool> changed, string? sign = null)
    {
        object content = sign is null ? label : new DockPanel { Children = { Small(sign), new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } } };
        var box = new CheckBox { Content = content, IsChecked = value, Style = Ui.Look("Switch") };
        AutomationProperties.SetName(box, label);
        box.Checked += (_, _) => { changed(true); Sounds.Play(Cue.On); };
        box.Unchecked += (_, _) => { changed(false); Sounds.Play(Cue.Off); };
        return box;
    }

    protected void Range(string label, double value, double from, double to, string unit, Action<double> changed, string sign, double step = 1)
    {
        var shown = Ui.Words($"{value:0}{unit}", 14.5, "GlassSoft");
        DockPanel.SetDock(shown, Dock.Right);
        var drawing = Small(sign);
        var slider = new Slider { Minimum = from, Maximum = to, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = Math.Max(step, (to - from) / 10) };
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, e) => { shown.Text = $"{e.NewValue:0}{unit}"; changed(e.NewValue); };
        _content.Children.Add(new DockPanel { Margin = new Thickness(0, _content.Children.Count == 0 ? 0 : 16, 0, 3), Children = { drawing, shown, Ui.Words(label, 15, weight: FontWeights.Medium) } });
        _content.Children.Add(slider);
    }

    protected static Button Quiet(string text, Action click, string? sign = null)
    {
        var button = Ui.Press(sign is null ? text : new DockPanel { Children = { Small(sign), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } }, text, click);
        (button.Height, button.Padding, button.HorizontalAlignment, button.Margin) = (40, new Thickness(16, 0, 16, 0), HorizontalAlignment.Left, new Thickness(0, 10, 0, 0));
        return button.Paint(BackgroundProperty, "GlassFill");
    }
}

/// <summary>How the program behaves: opening, language, start with Windows. What the bars look like is in <see cref="Personalize"/>.</summary>
public sealed class Configuration : OptionsDialog
{
    private readonly Desk _desk;
    private readonly Hub _hub;

    public Configuration(Desk desk) : base(desk, L.T("Configuración"), 470, 780)
    {
        (_desk, _hub) = (desk, desk.Hub);
        Body.Children.Add(_scroller);
        Build();
    }

    private void Build()
    {
        _content.Children.Clear();
        var s = _hub.Settings;
        Head(L.T("Cómo se abre"), sign: Ui.PointerIcon);
        _content.Children.Add(Row([(L.T("Al pasar el cursor"), false), (L.T("Con un clic"), true)], s.OpenOnClick, v => _hub.ChangeSettings(x => x.OpenOnClick = v), L.T("Cómo se abre")));
        var edge = Toggle(L.T("Llamarla desde el borde de la pantalla"), s.EdgeOpens, v => _hub.ChangeSettings(x => x.EdgeOpens = v));
        edge.Margin = new Thickness(0, 8, 0, 0);
        _content.Children.Add(edge);
        _content.Children.Add(Ui.Words(L.T("Si tus ventanas tapan la barra, deja el cursor quieto contra su borde y saldrá encima. Si en ese borde está la barra de tareas, usa el icono junto al reloj de Windows."), 13.5, "GlassSoft"));
        Head(L.T("Idioma"), sign: Ui.GlobeIcon);
        _content.Children.Add(Row(L.All.Select(l => (l.Name, l.Code)).Prepend((L.T("El de Windows"), L.Auto)), s.Language ?? L.Code, _desk.Speak, L.T("Idioma"), 14, 3));
        Head(L.T("Carátulas con física"), L.T("En la barra de juegos, gira la rueda del mouse o mueve el cursor: las carátulas se deslizan con peso y crecen al llegar a él, más cuanto más rápido vayas."), Ui.FlowIcon);
        _content.Children.Add(new FlowDemo());
        var flow = Toggle(L.T("Usarla en la barra de juegos"), s.Flow, v => _hub.ChangeSettings(x => x.Flow = v));
        flow.Margin = new Thickness(0, 8, 0, 0);
        _content.Children.Add(flow);
        Head(L.T("Sonidos"), L.T("Clics y gotas que acompañan cada movimiento."), Ui.SoundIcon);
        _content.Children.Add(Toggle(L.T("Efectos de sonido"), s.Sounds, v => { _hub.ChangeSettings(x => x.Sounds = v); Build(); }));
        if (s.Sounds)
        {
            _content.Children.Add(Toggle(L.T("También al pasar por los elementos"), s.HoverSounds, v => _hub.ChangeSettings(x => x.HoverSounds = v)));
            // Each step is heard at the volume it sets.
            Range(L.T("Volumen"), s.SoundLevel, 0, 100, " %", v => { _hub.ChangeSettings(x => x.SoundLevel = v); Sounds.Play(Cue.Tick, 1.2); }, Ui.SoundIcon, 5);
        }
        Head(L.T("General"), sign: Ui.GearIcon);
        _content.Children.Add(Toggle(L.T("Abrir con Windows"), _hub.StartsWithWindows, v => _hub.StartsWithWindows = v));
        _content.Children.Add(Toggle(L.T("Animaciones"), s.Animations, v => _hub.ChangeSettings(x => x.Animations = v)));
        _content.Children.Add(Toggle(L.T("Buscar carátulas que falten en internet"), s.AutoCovers, v => { _hub.ChangeSettings(x => x.AutoCovers = v); if (v) _ = _hub.CompleteCoversAsync(); }));
        var note = Ui.Words(L.T("Solo se envía el título del juego a las tiendas de Steam y Microsoft."), 13.5, "GlassSoft");
        _content.Children.Add(note);
        Head(L.T("Atajos"), sign: Ui.KeyIcon);
        var refused = Ui.Words(!Desk.SearchKeyWorks ? Taken(s.SearchKeys) : !Desk.LibraryKeyWorks ? Taken(s.LibraryKeys) : "", 13.5, "GlassSoft");
        AutomationProperties.SetLiveSetting(refused, AutomationLiveSetting.Assertive);
        void See() => refused.Visibility = refused.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        See();
        Keys(L.T("Buscar en todo"), s.SearchKeys, s.LibraryKeys, () => Desk.SearchKeyWorks, (x, keys) => x.SearchKeys = keys);
        Keys(L.T("Biblioteca de juegos"), s.LibraryKeys, s.SearchKeys, () => Desk.LibraryKeyWorks, (x, keys) => x.LibraryKeys = keys);
        _content.Children.Add(refused);
        Head(L.T("Más"), sign: Ui.MoreIcon);
        _content.Children.Add(Quiet(L.T("Repetir la guía de inicio"), () => { Close(); _desk.Welcome(); }));
        _content.Children.Add(Quiet(L.T("Abrir la biblioteca de juegos"), () => { Close(); _desk.OpenLibrary(); }));
        _content.Children.Add(Quiet(L.T("Ajustes de la biblioteca…"), () => { Close(); _desk.OpenLibrarySettings(); }));
        _content.Children.Add(Quiet(L.T("Abrir carpeta de datos"), _hub.OpenDataFolder));
        _content.Children.Add(Quiet(L.T("Cerrar Desklean"), Application.Current.Shutdown));
        _content.Children.Add(Engraving.Signature(_hub));
        var version = Ui.Words($"Desklean {App.Version}", 13, "GlassSoft");
        (version.HorizontalAlignment, version.Margin) = (HorizontalAlignment.Center, new Thickness(0, 12, 0, 4));
        _content.Children.Add(version);

        void Keys(string name, string keys, string other, Func<bool> works, Action<HubSettings, string> set)
        {
            KeyBox box = null!;
            box = new KeyBox(_desk, name, keys, to =>
            {
                if (to.Length > 0 && to == other) return L.T("Ese ya lo usa el otro atajo");
                _hub.ChangeSettings(x => set(x, to));
                _desk.Listen(true);
                if (works()) { Dispatcher.BeginInvoke(Build); return null; }
                // The one before keeps working.
                _hub.ChangeSettings(x => set(x, keys));
                _desk.Listen(true);
                return Taken(to);
            });
            box.Refused += why => { refused.Text = why; See(); };
            DockPanel.SetDock(box, Dock.Right);
            var words = Ui.Words(name, 15);
            words.VerticalAlignment = VerticalAlignment.Center;
            _content.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { box, words } });
        }
    }

    private static string Taken(string keys) => L.F($"{Shortcut.Parse(keys)?.Shown} lo usa otro programa. Elige otras teclas");
}

/// <summary>Says what to do while the bars are being arranged.</summary>
public sealed class ArrangeNote : GlassDialog
{
    public ArrangeNote(Desk desk) : base(desk, L.T("Mover las barras"), 440, 236)
    {
        var words = Ui.Words(L.T("Arrastra cada barra a donde quieras. Cerca de un borde o del centro se coloca sola, con el mismo margen que las demás. Si sueltas una sobre otra, se juntan."), 15, "GlassSoft");
        var done = Ui.Press(L.T("Listo"), L.T("Listo"), Close);
        done.Paint(BackgroundProperty, "GlassInk").Paint(ForegroundProperty, "GlassOnInk");
        (done.Height, done.Padding, done.IsDefault, done.HorizontalAlignment, done.VerticalAlignment) = (42, new Thickness(24, 0, 24, 0), true, HorizontalAlignment.Right, VerticalAlignment.Bottom);
        Body.Children.Add(words);
        Body.Children.Add(done);
    }
}
