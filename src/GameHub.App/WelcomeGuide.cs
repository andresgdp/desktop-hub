using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using GameHub.Core;
using GameHub.Core.Detection;

namespace GameHub.App;

/// <summary>
/// The first-run guide: what this is, then games, programs, folders and notes one step at a time, and how it is used. Tabs are only created at the end,
/// so leaving halfway changes nothing.
/// </summary>
public sealed class WelcomeGuide : GlassDialog
{
    private readonly Desk _desk;
    private readonly Hub _hub;
    private readonly StackPanel _head = new();
    private readonly ContentControl _page = new() { Focusable = false };
    private readonly UniformGrid _marks = new() { Rows = 1, Height = 4, Margin = new Thickness(0, 4, 0, 22) };
    private readonly Button _skip, _back, _next;
    private readonly (Func<UIElement> Make, string Title, string Text)[] _steps;

    private readonly HashSet<string> _programs = new(StringComparer.OrdinalIgnoreCase), _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _ownPrograms = [], _ownFolders = [];
    private IReadOnlyList<FoundProgram>? _found;
    private readonly HashSet<string> _starters = ["recientes"];
    private bool _board = true, _tasks = true, _scanning;
    private string _filter = "";
    private int _step, _covers;

    public WelcomeGuide(Desk desk) : base(desk, L.T("Guía de inicio"), 720, 700)
    {
        (_desk, _hub) = (desk, desk.Hub);
        _steps =
        [
            (Hello, L.T("Tu escritorio, en una barra"), L.T("Desklean reúne tus juegos, programas, documentos y notas en una barra de cristal, para que el escritorio quede sin iconos.")),
            (Hubs, L.T("Pestañas para empezar"), L.T("Dentro de la barra todo va en pestañas. Estas las acaba usando casi todo el mundo: quita las que no quieras, siempre puedes crear otras.")),
            (Games, L.T("Tus juegos"), L.T("Los de Steam, Epic y Riot aparecen solos. Los demás se leen de una carpeta con sus accesos directos, o se añaden uno a uno.") + (Shortcut.Parse(_hub.Settings.LibraryKeys) is { } big ? " " + L.F($"Con {big.Shown} los ves todos a pantalla grande.") : "")),
            (Programs, L.T("Programas de acceso rápido"), L.T("Marca los que usas a menudo. Irán juntos en la pestaña Programas.")),
            (Folders, L.T("Documentos y carpetas"), L.T("Cada carpeta que marques será una pestaña con lo que tenga dentro. Tus archivos no se mueven.")),
            (Physics, L.T("Carátulas con física"), L.T("Gira la rueda del mouse o mueve el cursor sobre tus juegos: se deslizan con peso y crecen al llegar a él, más cuanto más rápido vayas. Pruébalo aquí.")),
            (Using, L.T("Cómo se usa"), L.T("Lo que conviene saber para el día a día.")),
            (Ready, L.T("Todo listo"), L.T("Elige dónde va la barra. Lo demás se cambia cuando quieras en Personalizar.")),
        ];

        _skip = Big(L.T("Saltar la guía"), Close);
        _back = Big(L.T("Atrás"), () => Go(_step - 1));
        _next = Big(L.T("Siguiente"), Next);
        _next.Paint(BackgroundProperty, "GlassInk").Paint(ForegroundProperty, "GlassOnInk");
        _next.MinWidth = 132;
        _skip.Margin = new Thickness(-20, 0, 0, 0);
        _next.IsDefault = true;
        _back.Margin = new Thickness(0, 0, 6, 0);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { _back, _next } };
        DockPanel.SetDock(right, Dock.Right);
        var foot = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 16, 0, 0), Children = { right, _skip } };
        for (var i = 0; i < _steps.Length; i++) _marks.Children.Add(new Border { CornerRadius = new CornerRadius(2), Margin = new Thickness(i == 0 ? 0 : 3, 0, i == _steps.Length - 1 ? 0 : 3, 0) });
        foreach (var top in new FrameworkElement[] { _marks, _head }) DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        Body.Children.Add(new DockPanel { Children = { _marks, _head, foot, _page } });

        _hub.GamesChanged += OnGames;
        // However it ends, it is not offered again; it stays in Personalizar.
        Closed += (_, _) => { _hub.GamesChanged -= OnGames; if (_hub.Settings.WelcomePending) _hub.ChangeSettings(s => s.WelcomePending = false); };
        _ = FindProgramsAsync();
        Go(0);
    }

    private static Button Big(string text, Action click)
    {
        var button = Ui.Press(text, text, click);
        (button.Height, button.Padding) = (44, new Thickness(20, 0, 20, 0));
        return button;
    }

    private static Button Quiet(string text, Action click)
    {
        var button = Big(text, click);
        (button.Height, button.Margin) = (40, new Thickness(0, 0, 8, 0));
        return button.Paint(BackgroundProperty, "GlassFill");
    }

    public int Step => _step;
    public int Steps => _steps.Length;

    public void Go(int step)
    {
        _step = Math.Clamp(step, 0, _steps.Length - 1);
        var (make, title, text) = _steps[_step];
        for (var i = 0; i < _marks.Children.Count; i++) ((Border)_marks.Children[i]).Paint(BackgroundProperty, i <= _step ? "GlassInk" : "GlassFill2");
        AutomationProperties.SetName(_marks, L.F($"Paso {_step + 1} de {_steps.Length}"));
        _head.Children.Clear();
        _head.Children.Add(Ui.Words(title, 27, weight: FontWeights.Medium));
        var words = Ui.Words(text, 15.5, "GlassSoft");
        words.Margin = new Thickness(0, 6, 0, 20);
        _head.Children.Add(words);
        _back.Visibility = _step == 0 ? Visibility.Collapsed : Visibility.Visible;
        _skip.Visibility = _step == _steps.Length - 1 ? Visibility.Collapsed : Visibility.Visible;
        var label = _step == 0 ? L.T("Empezar") : _step == _steps.Length - 1 ? L.T("Terminar") : L.T("Siguiente");
        _next.Content = label;
        AutomationProperties.SetName(_next, label);
        Show(make());
    }

    private void Show(UIElement page)
    {
        _page.Content = page;
        if (!_hub.Settings.Animations) return;
        page.Opacity = 0;
        Ui.Fade(page, 1, 240, 0, true);
    }

    private void Next()
    {
        if (_step < _steps.Length - 1) { Go(_step + 1); return; }
        var plan = new WelcomePlan { Board = _board, Tasks = _tasks };
        plan.Programs.AddRange((_found ?? []).Select(p => p.Path).Concat(_ownPrograms).Where(_programs.Contains));
        plan.Folders.AddRange(ChosenFolders());
        plan.Starters.AddRange(Offered().Where(o => _starters.Contains(o.Id) && !(o.Folder is { } f && plan.Folders.Any(p => string.Equals(p.Path, f, StringComparison.OrdinalIgnoreCase)))).Select(o => (o.Name, o.Folder, o.Sort, o.Sign)));
        _hub.EditLayout(s => plan.Apply(s, _hub.Data));
        Sounds.Play(Cue.Done);
        Close();
    }

    // ---- Steps ----

    private UIElement Hello()
    {
        var rows = new StackPanel();
        rows.Children.Add(_hub.Settings.OpenOnClick
            ? Fact(Ui.PointerIcon, L.T("Se abre con un clic"), L.T("En reposo muestra la hora y los widgets que elijas. Se cierra al apartar el cursor."))
            : Fact(Ui.PointerIcon, L.T("Se abre al pasar el cursor"), L.T("En reposo muestra la hora y los widgets que elijas. Se cierra al apartar el cursor.")));
        rows.Children.Add(Fact(Ui.TabsIcon, L.T("Dentro hay pestañas"), L.T("De juegos, de programas o carpetas, de notas y de tareas. Si arrastras una fuera, tendrá su propia barra.")));
        rows.Children.Add(Fact(Ui.PlusIcon, L.T("Arrastra lo que quieras"), L.T("Suelta archivos, programas o carpetas sobre una pestaña. Son accesos: al quitarlos, el archivo sigue en su sitio.")));
        rows.Children.Add(Fact(Ui.TuneIcon, L.T("Hazla tuya"), L.T("Lugar, tamaño, cristal y widgets se cambian en Personalizar.")));
        return rows;
    }

    /// <summary>What nobody would find out alone: the way in when it is covered, the way back, and what each button is for.</summary>
    private UIElement Using()
    {
        var rows = new StackPanel();
        rows.Children.Add(Fact(Ui.FrontIcon, L.T("Si tus ventanas la tapan"), L.T("Ábrela con el icono junto al reloj de Windows, o deja el cursor quieto en el borde de la pantalla donde está, si no es el de la barra de tareas.")));
        rows.Children.Add(Fact(Ui.SearchIcon, L.T("Busca en todo"), (Shortcut.Parse(_hub.Settings.SearchKeys) is { } keys ? L.F($"Con {keys.Shown}, desde cualquier programa.") : L.T("Con la lupa de la barra abierta.")) + " " + L.T("Encuentra también notas, tareas y programas instalados.")));
        rows.Children.Add(Fact(Ui.UndoIcon, L.T("Clic derecho para lo demás"), L.T("Sobre un elemento, una pestaña o la barra: editar, ordenar, mover o quitar. Si te equivocas, pulsa Deshacer en el aviso.")));
        rows.Children.Add(Heading(L.T("Los botones de la barra abierta"), 2));
        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var (glyph, name) in new[]
        {
            (Ui.SearchIcon, L.T("Buscar")), (Ui.PlusIcon, L.T("Añadir cosas o una pestaña")), (Ui.MoreIcon, L.T("Opciones de la pestaña")), (Ui.PinIcon, L.T("Mantener abierta")),
            (Ui.FrontIcon, L.T("Siempre visible")), (Ui.MoveIcon, L.T("Arrastra para mover la barra")), (Ui.TuneIcon, L.T("Personalizar")), (Ui.GearIcon, L.T("Configuración")),
        })
        {
            var icon = Ui.Icon(glyph, 21, 1.5);
            icon.Margin = new Thickness(2, 0, 12, 0);
            DockPanel.SetDock(icon, Dock.Left);
            var words = Ui.Words(name, 14.5, "GlassSoft");
            words.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(new DockPanel { MinHeight = 32, Margin = new Thickness(0, 0, 12, 0), Children = { icon, words } }.Paint(System.Windows.Documents.TextElement.ForegroundProperty, "GlassInk"));
        }
        rows.Children.Add(grid);
        return Scroller(rows);
    }

    private static DockPanel Fact(string glyph, string title, string text)
    {
        var plate = new Border { Width = 52, Height = 52, CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 18, 0), Child = Ui.Icon(glyph, 27, 1.5) }.Paint(BackgroundProperty, "GlassFill");
        plate.Paint(System.Windows.Documents.TextElement.ForegroundProperty, "GlassInk");
        DockPanel.SetDock(plate, Dock.Left);
        var words = Ui.Words(text, 14.5, "GlassSoft");
        words.Margin = new Thickness(0, 3, 0, 0);
        return new DockPanel { Margin = new Thickness(0, 3, 0, 15), Children = { plate, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Words(title, 16.5, weight: FontWeights.Medium), words } } } };
    }

    private void OnGames()
    {
        // Covers arrive one by one; only this step shows them.
        if (_steps[_step].Make == Games) _page.Content = Games();
    }

    private UIElement Games()
    {
        var stamp = ++_covers;
        var panel = new StackPanel();
        var games = _hub.Games.Where(g => !g.IsUtility && !g.Hidden).ToList();
        var waiting = !_hub.Scanned || _scanning;
        var count = Ui.Words(waiting ? L.T("Buscando juegos…") : games.Count switch { 0 => L.T("Todavía no hay juegos"), 1 => L.T("1 juego encontrado"), _ => L.F($"{games.Count} juegos encontrados") }, 17, weight: FontWeights.Medium);
        AutomationProperties.SetLiveSetting(count, AutomationLiveSetting.Polite);
        panel.Children.Add(count);
        var from = string.Join("   ", games.GroupBy(g => g.Platform).OrderByDescending(g => g.Count()).Select(g => $"{(g.Key == GamePlatform.Standalone ? L.T("Otros") : Text.Platform(g.Key))}: {g.Count()}"));
        if (from.Length > 0) { var words = Ui.Words(from, 14.5, "GlassSoft"); words.Margin = new Thickness(0, 4, 0, 0); panel.Children.Add(words); }

        var covers = new WrapPanel { Height = 126, Margin = new Thickness(0, 16, 0, 0), ClipToBounds = true };
        foreach (var game in games.OrderBy(g => g.Artwork.Cover is null).Take(7)) covers.Children.Add(Cover(game, stamp));
        if (games.Count > 0) panel.Children.Add(covers);

        var folder = Ui.Words(_hub.GamesFolder + (Directory.Exists(_hub.GamesFolder) ? "" : "  " + L.T("(no existe todavía)")), 14.5, "GlassSoft");
        (folder.TextWrapping, folder.TextTrimming, folder.ToolTip) = (TextWrapping.NoWrap, TextTrimming.CharacterEllipsis, _hub.GamesFolder);
        folder.Margin = new Thickness(0, 3, 0, 12);
        panel.Children.Add(Heading(L.T("Carpeta de juegos sueltos"), 20));
        panel.Children.Add(folder);
        panel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                Quiet(L.T("Elegir carpeta…"), () => { if (Menus.PickFolder(Directory.Exists(_hub.GamesFolder) ? _hub.GamesFolder : null) is { } chosen) _ = UseFolderAsync(chosen); }),
                Quiet(L.T("Añadir un juego…"), () => { foreach (var file in Menus.PickFiles(Menus.ProgramFiles) ?? []) _hub.AddManual(Menus.TitleOf(file), file, null); _ = _hub.CompleteCoversAsync(); }),
            },
        });
        var online = Toggle(L.T("Buscar carátulas que falten en internet"), _hub.Settings.AutoCovers, v => { _hub.ChangeSettings(s => s.AutoCovers = v); if (v) _ = _hub.CompleteCoversAsync(); });
        online.Margin = new Thickness(0, 14, 0, 0);
        panel.Children.Add(online);
        panel.Children.Add(Ui.Words(L.T("Solo se envía el título del juego a las tiendas de Steam y Microsoft."), 13.5, "GlassSoft"));
        return Scroller(panel);
    }

    private Border Cover(HubGame game, int stamp)
    {
        var name = Ui.Words(game.Title, 11.5);
        (name.TextAlignment, name.VerticalAlignment, name.Margin, name.TextTrimming) = (TextAlignment.Center, VerticalAlignment.Center, new Thickness(6), TextTrimming.CharacterEllipsis);
        var card = new Border { Width = 82, Height = 123, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 11, 8), Child = name, ToolTip = game.Title }.Paint(BackgroundProperty, "GlassFill");
        _ = Draw();
        return card;

        async Task Draw()
        {
            if (await Images.LoadAsync(game.Artwork.Cover, 164) is not { } image || stamp != _covers) return;
            card.Background = Ui.Frozen(new ImageBrush(image) { Stretch = Stretch.UniformToFill });
            card.Child = null;
        }
    }

    private async Task UseFolderAsync(string folder)
    {
        _hub.ChangeSettings(s => s.GamesFolder = folder);
        _scanning = true;
        OnGames();
        try { await _hub.RescanAsync(); }
        finally { _scanning = false; OnGames(); }
    }

    private async Task FindProgramsAsync()
    {
        var mine = _hub.Settings.Sections.SelectMany(s => s.Items).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Games already have their own tab.
        var folder = _hub.GamesFolder;
        var found = await Task.Run(() => ProgramFinder.Find().Where(p => !mine.Contains(p.Path) && !p.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)).ToList());
        _found = found;
        if (_steps[_step].Make == Programs) _page.Content = Programs();
    }

    private UIElement Programs()
    {
        var tiles = new WrapPanel();
        var count = Ui.Words("", 14.5, "GlassSoft");
        var box = new TextBox { Style = Ui.Look("GlassBox"), Text = _filter };
        AutomationProperties.SetName(box, L.T("Filtrar programas"));
        var hint = Ui.Words(L.T("Filtrar programas"), 15, "GlassSoft");
        (hint.IsHitTestVisible, hint.VerticalAlignment, hint.Margin) = (false, VerticalAlignment.Center, new Thickness(15, 0, 0, 0));
        var other = Quiet(L.T("Elegir otro…"), () =>
        {
            foreach (var file in Menus.PickFiles(Menus.ProgramFiles) ?? [])
            {
                if (!_ownPrograms.Contains(file, StringComparer.OrdinalIgnoreCase)) _ownPrograms.Insert(0, file);
                _programs.Add(file);
            }
            Fill();
        });
        (other.Height, other.Margin) = (42, new Thickness(8, 0, 0, 0));
        DockPanel.SetDock(other, Dock.Right);
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12), Children = { other, new Grid { Children = { box, hint } } } };
        DockPanel.SetDock(top, Dock.Top);
        count.Margin = new Thickness(0, 10, 0, 0);
        AutomationProperties.SetLiveSetting(count, AutomationLiveSetting.Polite);
        DockPanel.SetDock(count, Dock.Bottom);
        box.TextChanged += (_, _) => { _filter = box.Text; Fill(); };
        Fill();
        return new DockPanel { Children = { top, count, Scroller(tiles) } };

        void Fill()
        {
            hint.Visibility = _filter.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            tiles.Children.Clear();
            var wanted = Library.Fold(_filter.Trim());
            foreach (var program in _ownPrograms.Select(p => new FoundProgram(Menus.TitleOf(p), p, true)).Concat(_found ?? []))
                if (Library.Fold(program.Title).Contains(wanted, StringComparison.Ordinal)) tiles.Children.Add(ProgramTile(program, Count));
            if (tiles.Children.Count == 0) tiles.Children.Add(Ui.Words(_found is null ? L.T("Buscando programas…") : L.T("No hay ninguno con ese nombre. Usa «Elegir otro» para buscarlo tú."), 15, "GlassSoft"));
            Count();
        }
        void Count() => count.Text = _programs.Count switch { 0 => L.T("Ninguno marcado. También puedes añadirlos después."), 1 => L.T("1 marcado"), _ => L.F($"{_programs.Count} marcados") };
    }

    private ToggleButton ProgramTile(FoundProgram program, Action changed)
    {
        var picture = new Border { Width = 40, Height = 40, Margin = new Thickness(0, 4, 0, 7) };
        var name = Ui.Words(program.Title, 12.5);
        (name.TextAlignment, name.TextTrimming, name.Height, name.LineHeight, name.LineStackingStrategy) = (TextAlignment.Center, TextTrimming.CharacterEllipsis, 32, 15.5, LineStackingStrategy.BlockLineHeight);
        var tile = new ToggleButton { Style = Ui.Look("PickTile"), Width = 122, Height = 104, Margin = new Thickness(0, 0, 8, 8), IsChecked = _programs.Contains(program.Path), ToolTip = program.Title, Content = new StackPanel { Children = { picture, name } } };
        AutomationProperties.SetName(tile, program.Title);
        tile.Click += (_, _) => { if (tile.IsChecked == true) _programs.Add(program.Path); else _programs.Remove(program.Path); changed(); };
        // Hundreds of icons are only asked for as they come into view.
        tile.Loaded += async (_, _) =>
        {
            if (picture.Child is not null || await Pictures.IconAsync(program.Path) is not { } icon) return;
            var image = new Image { Source = icon };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            picture.Child = image;
        };
        return tile;
    }

    private static IEnumerable<(string Name, string Path, string Sign)> KnownFolders()
    {
        static string Of(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        (string, string, string)[] all =
        [
            (L.T("Documentos"), Of(Environment.SpecialFolder.MyDocuments), "documento"),
            (L.T("Descargas"), Path.Combine(Of(Environment.SpecialFolder.UserProfile), "Downloads"), "carpeta"),
            (L.T("Escritorio"), Of(Environment.SpecialFolder.DesktopDirectory), "pantalla"),
            (L.T("Imágenes"), Of(Environment.SpecialFolder.MyPictures), "camara"),
            (L.T("Música"), Of(Environment.SpecialFolder.MyMusic), "musica"),
            (L.T("Vídeos"), Of(Environment.SpecialFolder.MyVideos), "camara"),
        ];
        return all.Where(f => Directory.Exists(f.Item2));
    }

    private static string NameOf(string folder) => Path.GetFileName(folder) is { Length: > 0 } name ? name : folder;

    private IEnumerable<(string Name, string Path, string Sign)> AllFolders() => KnownFolders().Concat(_ownFolders.Select(p => (NameOf(p), p, "carpeta")));

    private IEnumerable<(string Path, string Name)> ChosenFolders() =>
        AllFolders().Where(f => _folders.Contains(f.Path) && !WelcomePlan.Shows(_hub.Settings, f.Path)).Select(f => (f.Path, f.Name));

    private UIElement Folders()
    {
        var rows = new StackPanel();
        foreach (var (name, path, sign) in AllFolders())
        {
            var shown = WelcomePlan.Shows(_hub.Settings, path);
            rows.Children.Add(Choice(Signs.All.First(s => s.Id == sign).Data, name, shown ? L.T("Ya tiene su pestaña") : path, shown || _folders.Contains(path), v => { if (v) _folders.Add(path); else _folders.Remove(path); }, !shown));
        }
        var other = Quiet(L.T("Elegir otra carpeta…"), () =>
        {
            if (Menus.PickFolder() is not { } folder) return;
            if (!KnownFolders().Any(f => string.Equals(f.Path, folder, StringComparison.OrdinalIgnoreCase)) && !_ownFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) _ownFolders.Add(folder);
            _folders.Add(folder);
            _page.Content = Folders();
        });
        (other.HorizontalAlignment, other.Margin) = (HorizontalAlignment.Left, new Thickness(0, 6, 0, 0));
        rows.Children.Add(other);
        return Scroller(rows);
    }

    private sealed record Offer(string Id, string Name, string Text, string? Folder, ItemSort Sort, string Sign);

    /// <summary>What suits most people besides games and programs. A folder that is not there is not offered.</summary>
    private static IEnumerable<Offer> Offered()
    {
        yield return new("recientes", L.T("Descargas"), L.T("Lo último que has bajado, primero lo más nuevo."), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), ItemSort.Newest, "carpeta");
        var captures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        if (Directory.Exists(captures)) yield return new("capturas", L.T("Capturas"), L.T("Tus capturas de pantalla, para arrastrarlas a un chat o un correo."), captures, ItemSort.Newest, "camara");
        yield return new("proyecto", L.T("Proyecto"), L.T("Vacía, para juntar lo que tienes entre manos: archivos, carpetas y programas."), null, ItemSort.Auto, "maletin");
    }

    private bool Present(Offer o) => o.Folder is null ? _hub.Settings.Sections.Any(s => s.Name == o.Name) : WelcomePlan.Shows(_hub.Settings, o.Folder);

    private UIElement Hubs()
    {
        var rows = new StackPanel();
        string Sign(string id) => Signs.All.First(s => s.Id == id).Data;
        rows.Children.Add(Choice(Sign("mando"), L.T("Juegos"), L.T("Se prepara en el paso siguiente."), true, _ => { }, false));
        rows.Children.Add(Choice(Sign("apps"), L.T("Programas"), L.T("Los eliges dentro de dos pasos."), true, _ => { }, false));
        bool board = WelcomePlan.Has(_hub.Settings, SectionKind.Board), tasks = WelcomePlan.Has(_hub.Settings, SectionKind.Tasks);
        rows.Children.Add(Choice(Sign("tareas"), L.T("Tareas"), tasks ? L.T("Ya tienes una lista") : L.T("Lo que toca hoy y lo que repites cada día, con calendario."), tasks || _tasks, v => _tasks = v, !tasks));
        rows.Children.Add(Choice(Sign("tablero"), L.T("Tablero"), board ? L.T("Ya tienes uno") : L.T("Notas, claves y dibujos. Las claves se guardan cifradas en tu PC."), board || _board, v => _board = v, !board));
        foreach (var offer in Offered())
        {
            var there = Present(offer);
            rows.Children.Add(Choice(Sign(offer.Sign), offer.Name, there ? L.T("Ya tiene su pestaña") : offer.Text, there || _starters.Contains(offer.Id), v => { if (v) _starters.Add(offer.Id); else _starters.Remove(offer.Id); }, !there));
        }
        return Scroller(rows);
    }

    private UIElement Physics()
    {
        var rows = new StackPanel();
        rows.Children.Add(new FlowDemo());
        var use = Toggle(L.T("Usarla en la barra de juegos (recomendado)"), _hub.Settings.Flow, v => _hub.ChangeSettings(s => s.Flow = v));
        use.Margin = new Thickness(0, 18, 0, 0);
        rows.Children.Add(use);
        var note = Ui.Words(_hub.Settings.Animations ? L.T("Se apaga cuando quieras en Configuración.") : L.T("Las animaciones están apagadas en Configuración."), 14.5, "GlassSoft");
        note.Margin = new Thickness(0, 4, 0, 0);
        rows.Children.Add(note);
        return rows;
    }

    private UIElement Ready()
    {
        var rows = new StackPanel();
        var main = _hub.Settings.Docks.First(d => d.Id == "main");
        var grid = new UniformGrid { Rows = 1 };
        foreach (var (name, edge) in new[] { (L.T("Abajo"), DockEdge.Bottom), (L.T("Arriba"), DockEdge.Top), (L.T("Izquierda"), DockEdge.Left), (L.T("Derecha"), DockEdge.Right) })
        {
            var option = new RadioButton { Content = name, GroupName = "place", Style = Ui.Look("Segment"), IsChecked = main.Edge == edge };
            AutomationProperties.SetName(option, L.F($"Lugar de la barra: {name}"));
            option.Click += (_, _) => _hub.ChangeSettings(_ => Layout.Settle(main, edge, 1));
            grid.Children.Add(option);
        }
        rows.Children.Add(Heading(L.T("Lugar de la barra"), 0));
        rows.Children.Add(new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(3), Margin = new Thickness(0, 8, 0, 14), Child = grid }.Paint(BackgroundProperty, "GlassFill"));
        rows.Children.Add(Toggle(L.T("Abrir con Windows"), _hub.StartsWithWindows, v => _hub.StartsWithWindows = v));

        List<string> tabs = [];
        if (_programs.Count > 0) tabs.Add($"{L.T("Programas")} ({_programs.Count})");
        tabs.AddRange(ChosenFolders().Select(f => f.Name));
        if (_board && !WelcomePlan.Has(_hub.Settings, SectionKind.Board)) tabs.Add(L.T("Tablero"));
        if (_tasks && !WelcomePlan.Has(_hub.Settings, SectionKind.Tasks)) tabs.Add(L.T("Tareas"));
        tabs.AddRange(Offered().Where(o => _starters.Contains(o.Id) && !tabs.Contains(o.Name) && !Present(o)).Select(o => o.Name));
        rows.Children.Add(Heading(L.T("Pestañas que se añadirán"), 16));
        var list = Ui.Words(tabs.Count > 0 ? string.Join(", ", tabs) : L.T("Ninguna por ahora. Se crean con el botón + de la barra."), 15, "GlassSoft");
        list.Margin = new Thickness(0, 4, 0, 0);
        rows.Children.Add(list);
        rows.Children.Add(Heading(L.T("Para volver aquí"), 20));
        var again = Ui.Words(L.T("La guía se repite desde Configuración.") + " " + L.T("Para mover una barra, arrástrala, también a otra pantalla."), 15, "GlassSoft");
        again.Margin = new Thickness(0, 4, 0, 0);
        rows.Children.Add(again);
        rows.Children.Add(Engraving.Signature(_hub));
        var sign = Ui.Icon(Ui.StarIcon, 17, 1.4);
        sign.Margin = new Thickness(0, 0, 8, 0);
        var star = Ui.Press(new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, new TextBlock { Text = L.T("Si te gusta, dale una estrella en GitHub"), VerticalAlignment = VerticalAlignment.Center } } }, L.T("Si te gusta, dale una estrella en GitHub"), Engraving.OpenProject);
        (star.Height, star.Padding, star.HorizontalAlignment, star.Margin) = (38, new Thickness(16, 0, 18, 0), HorizontalAlignment.Center, new Thickness(0, 12, 0, 4));
        rows.Children.Add(star.Paint(BackgroundProperty, "GlassFill"));
        return Scroller(rows);
    }

    // ---- Pieces ----

    private static TextBlock Heading(string text, double above)
    {
        var title = Ui.Words(text, 15.5, weight: FontWeights.Medium);
        title.Margin = new Thickness(0, above, 0, 0);
        return title;
    }

    private static CheckBox Toggle(string label, bool value, Action<bool> changed)
    {
        var box = new CheckBox { Content = label, IsChecked = value, Style = Ui.Look("Switch") };
        box.Click += (_, _) => { changed(box.IsChecked == true); Sounds.Play(box.IsChecked == true ? Cue.On : Cue.Off); };
        return box;
    }

    private static CheckBox Choice(string glyph, string title, string text, bool value, Action<bool> changed, bool enabled)
    {
        var icon = Ui.Icon(glyph, 26, 1.5);
        icon.Margin = new Thickness(2, 0, 16, 0);
        DockPanel.SetDock(icon, Dock.Left);
        var words = Ui.Words(text, 13.5, "GlassSoft");
        (words.TextTrimming, words.Margin) = (TextTrimming.CharacterEllipsis, new Thickness(0, 2, 0, 0));
        var box = Toggle("", value, changed);
        box.Content = new DockPanel { Children = { icon, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Words(title, 15.5, weight: FontWeights.Medium), words } } } };
        (box.MinHeight, box.IsEnabled) = (62, enabled);
        AutomationProperties.SetName(box, title);
        return box;
    }
}
