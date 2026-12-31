using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using GameHub.Core;
using Microsoft.Win32;

namespace GameHub.App;

/// <summary>What can be done with each thing of a bar.</summary>
public static class Menus
{
    private static string ImageFiles => $"{L.T("Imágenes")}|*.png;*.jpg;*.jpeg;*.ico;*.bmp|{L.T("Todos los archivos")}|*.*";

    public static string ProgramFiles => $"{L.T("Programas")}|*.exe;*.lnk;*.url;*.bat";

    /// <summary>The kinds of tab one can create, each with the name it starts with.</summary>
    public static void Kinds(ItemsControl menu, Action<SectionKind, string> chosen)
    {
        foreach (var (kind, text, name, sign) in new[]
        {
            (SectionKind.Items, L.T("Archivos y programas"), L.T("Nueva pestaña"), "carpeta"),
            (SectionKind.Board, L.T("Tablero: notas, claves y dibujos"), L.T("Tablero"), "tablero"),
            (SectionKind.Tasks, L.T("Lista de tareas"), L.T("Tareas"), "tareas"),
        })
            menu.Item(text, () => chosen(kind, name), sign: Signs.All.First(s => s.Id == sign).Data);
    }

    /// <summary>The + button: things for the tab in view, or another tab.</summary>
    public static ContextMenu Plus(Desk desk, HubSection? section, Action<SectionKind, string> chosen)
    {
        var menu = Ui.Menu();
        if (section is null || BarPage.Suits(section)) { Kinds(menu, chosen); return menu; }
        AddTo(menu, desk, section);
        menu.Line();
        Kinds(menu.Item(L.T("Nueva pestaña")), chosen);
        return menu;
    }

    /// <summary>The two places a tab can be in: with the others in the hub, or on the desktop with a bar of its own.</summary>
    public static bool CanLeave(Hub hub, HubSection section) =>
        section.DockId != "main" || hub.Settings.Sections.Count(s => s.DockId == "main" && s.Visible && s != section) > 0;

    public static void Place(Hub hub, HubSection section, bool alone)
    {
        if (alone == (section.DockId != "main")) return;
        hub.EditLayout(s => { if (alone) Layout.Separate(s, section.Id); else Layout.Join(s, section.Id); });
    }

    public static string TitleOf(string file) => Path.GetFileNameWithoutExtension(file).Replace(" - Acceso directo", "");

    public static ContextMenu Item(Desk desk, HubItem item)
    {
        var hub = desk.Hub;
        var section = hub.Section(item.SectionId);
        var menu = Ui.Menu();
        // Something installed that only the search has shown.
        var loose = item.SectionId.Length == 0;
        menu.Item(L.T("Abrir"), () => { if (ItemLauncher.Open(item) is { } error) hub.Notify(error); }, !item.Missing);
        menu.Item(L.T("Mostrar en su carpeta"), () => { if (ItemLauncher.Reveal(item) is { } error) hub.Notify(error); });
        menu.Line();
        var others = hub.Settings.Sections.Where(s => s.Kind == SectionKind.Items && s.Id != item.SectionId).ToList();
        if (others.Count > 0)
        {
            var move = loose ? null : menu.Item(L.T("Mover a"));
            var add = menu.Item(loose ? L.T("Añadir a") : L.T("Añadir también a"));
            foreach (var other in others)
            {
                move?.Item(other.Name, () =>
                {
                    hub.EditLayout(s => Layout.SendItem(s, hub.Data, item, other.Id));
                    hub.Notify(L.F($"{item.Title} ahora está en {other.Name}"));
                }, sign: Signs.For(other));
                add.Item(other.Name, () => Receive(desk, other, [item.Path]), sign: Signs.For(other));
            }
        }
        if (loose) return menu;
        menu.Item(section is null ? L.T("Quitar") : L.F($"Quitar de {section.Name}"), () => TakeOut(hub, section, [item], L.F($"{item.Title} ya no está aquí. El archivo sigue en su sitio")));
        menu.Line();
        menu.Item(L.T("Cambiar nombre…"), () => Ask.Text(desk, L.T("Cambiar nombre"), L.T("Solo cambia aquí; el archivo no se toca."), item.Title, L.T("Guardar"), name => hub.EditItem(item.Id, o => o.Title = name)));
        var icon = menu.Item(L.T("Icono"));
        icon.Item(L.T("Elegir una imagen…"), () => { if (PickImage() is { } file) hub.EditItem(item.Id, o => o.Icon = hub.Keep(file)); });
        icon.Item(L.T("Volver al original"), () => hub.EditItem(item.Id, o => o.Icon = null), item.CustomIcon is not null);
        menu.Item(item.Pinned ? L.T("Dejar de fijar") : L.T("Fijar al principio"), () => hub.EditLayout(s => Layout.Pin(s, hub.Data, item, !item.Pinned)));
        if (section is not null) { Steps(menu, hub, section, item.Id); SortBy(menu, hub, section); }
        return menu;
    }

    /// <summary>Takes things out of a tab, and offers to leave it as it was.</summary>
    private static void TakeOut(Hub hub, HubSection? section, IReadOnlyList<HubItem> items, string said)
    {
        if (section is null) { hub.EditLayout(s => { foreach (var item in items) Layout.RemoveItem(s, item); }); return; }
        List<string> held = [.. section.Items], removed = [.. section.Removed], dropped = [.. section.Dropped], order = [.. section.Order];
        hub.EditLayout(s => { foreach (var item in items) Layout.RemoveItem(s, item); });
        hub.Undoable(said, () => hub.EditLayout(_ => (section.Items, section.Removed, section.Dropped, section.Order) = (held, removed, dropped, order)));
    }

    /// <summary>Sorts a whole section. Choosing any of these replaces the order made by hand.</summary>
    public static void SortBy(ItemsControl menu, Hub hub, HubSection section)
    {
        var byHand = section.Order.Count > 0;
        var sorts = menu.Item(L.T("Ordenar por"));
        if (section.Kind == SectionKind.Games)
        {
            foreach (var (name, sort) in new[] { (L.T("Jugados recientemente"), SortMode.Recent), (L.T("Nombre"), SortMode.Name), (L.T("Más jugados"), SortMode.MostPlayed) })
                sorts.Item(name, () => { hub.EditLayout(s => { s.Sort = sort; section.Order.Clear(); }); hub.Rebuild(); }, ticked: !byHand && hub.Settings.Sort == sort);
        }
        else
        {
            foreach (var (name, sort) in new[] { (L.T("Automático"), ItemSort.Auto), (L.T("Nombre"), ItemSort.Name), (L.T("Fecha: más recientes primero"), ItemSort.Newest), (L.T("Fecha: más antiguos primero"), ItemSort.Oldest), (L.T("Tipo de archivo"), ItemSort.Type) })
                sorts.Item(name, () => hub.EditLayout(_ => { section.Sort = sort; section.Order.Clear(); }), ticked: !byHand && section.Sort == sort);
        }
        if (byHand) sorts.Item(L.T("A mano"), enabled: false, ticked: true);
    }

    /// <summary>The same as dragging a tile, one place at a time.</summary>
    private static void Steps(ItemsControl menu, Hub hub, HubSection section, string id)
    {
        var shown = hub.Shown(section);
        var at = shown.IndexOf(id);
        if (at < 0) return;
        void By(int by) => hub.EditLayout(s => Layout.Arrange(s, section.Id, hub.Shown(section), id, by));
        menu.Item(L.T("Mover antes"), () => By(-1), at > 0);
        menu.Item(L.T("Mover después"), () => By(1), at < shown.Count - 1);
    }

    public static ContextMenu Game(Desk desk, HubGame game, HubSection? section = null)
    {
        var hub = desk.Hub;
        var menu = Ui.Menu();
        var running = hub.IsRunning(game.Id);
        menu.Item(Text.Action(game, running), () => { if (game.State == InstallState.Broken) desk.OpenLibrary(game.Id); else hub.Launch(game); }, !running);
        menu.Item(game.Favorite ? L.T("Quitar de favoritos") : L.T("Marcar como favorito"), () => hub.Edit(game.Id, o => o.Favorite = !game.Favorite));
        menu.Line();
        menu.Item(L.T("Elegir carátula…"), () => new CoverPicker(desk, game).Present());
        menu.Item(L.T("Cambiar nombre…"), () => Ask.Text(desk, L.T("Cambiar nombre"), L.T("Así aparecerá el juego."), game.Title, L.T("Guardar"), name => hub.Edit(game.Id, o => o.Title = name)));
        menu.Item(L.T("Más opciones en la biblioteca"), () => desk.OpenLibrary(game.Id));
        if (section is not null) { Steps(menu, hub, section, game.Id); SortBy(menu, hub, section); }
        menu.Line();
        if (game.IsManual) menu.Item(L.T("Quitar juego"), () => hub.RemoveManual(game.Id));
        else menu.Item(L.T("Ocultar"), () => { hub.Edit(game.Id, o => o.Hidden = true); hub.Undoable(L.F($"{game.Title} está oculto. Puedes recuperarlo en la biblioteca"), () => hub.Edit(game.Id, o => o.Hidden = false)); });
        return menu;
    }

    /// <summary>What the + tile offers.</summary>
    public static ContextMenu Add(Desk desk, HubSection section)
    {
        var menu = Ui.Menu();
        AddTo(menu, desk, section);
        return menu;
    }

    private static void AddTo(ItemsControl menu, Desk desk, HubSection section)
    {
        if (section.Kind == SectionKind.Games)
        {
            menu.Item(L.T("Añadir juego…"), () => { if (PickFiles(ProgramFiles) is { } files) Receive(desk, section, files); });
            return;
        }
        OpenFolders(menu, desk, section);
        menu.Item(L.T("Añadir archivos o programas…"), () => { if (PickFiles($"{L.T("Todos los archivos")}|*.*", FolderOf(section)) is { } files) Receive(desk, section, files); });
        menu.Item(L.T("Añadir el acceso a una carpeta…"), () => { if (PickFolder(FolderOf(section)) is { } folder) Receive(desk, section, [folder]); });
        menu.Item(section.Folders.Count > 0 ? L.T("Mostrar aquí también otra carpeta…") : L.T("Mostrar aquí lo que hay en una carpeta…"), () =>
        {
            if (PickFolder(FolderOf(section)) is { } folder) desk.Hub.EditLayout(_ => { if (!section.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) { section.Folders.Add(folder); section.ShowFolders = true; } });
        });
    }

    /// <summary>Opens in Explorer the folders a section shows, to tidy the real files.</summary>
    private static void OpenFolders(ItemsControl menu, Desk desk, HubSection section)
    {
        void Open(string folder) { if (ItemLauncher.OpenFolder(folder) is { } error) desk.Hub.Notify(error); }
        if (section.Folders.Count == 0) return;
        if (section.Folders is [var only]) menu.Item(L.F($"Ir a la carpeta «{NameOf(only)}»"), () => Open(only)).ToolTip = only;
        else
        {
            var all = menu.Item(L.T("Ir a la carpeta"));
            foreach (var folder in section.Folders.ToList()) all.Item(NameOf(folder), () => Open(folder)).ToolTip = folder;
        }
        menu.Line();
    }

    private static string NameOf(string folder) => Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } name ? name : folder;

    /// <summary>Where the choosers of a section start: the folder it already shows.</summary>
    private static string? FolderOf(HubSection section) => section.Folders.FirstOrDefault(Directory.Exists);

    public static ContextMenu Section(Desk desk, HubSection section)
    {
        var hub = desk.Hub;
        var menu = Ui.Menu();
        if (!BarPage.Suits(section)) { SortBy(menu, hub, section); menu.Line(); AddTo(menu, desk, section); }
        if (section.Kind == SectionKind.Items)
        {
            if (section.Folders.Count > 0)
            {
                var folders = menu.Item(L.T("Dejar de mostrar la carpeta"));
                foreach (var folder in section.Folders.ToList()) folders.Item(folder, () => hub.EditLayout(_ => section.Folders.Remove(folder)));
                menu.Item(L.T("Mostrar también subcarpetas"), () => hub.EditLayout(_ => section.ShowFolders = !section.ShowFolders), ticked: section.ShowFolders);
            }
            var names = menu.Item(L.T("Nombres bajo los iconos"));
            names.Item(L.T("Automático"), () => hub.EditLayout(_ => section.ShowNames = null), ticked: section.ShowNames is null);
            names.Item(L.T("Siempre"), () => hub.EditLayout(_ => section.ShowNames = true), ticked: section.ShowNames == true);
            names.Item(L.T("Nunca"), () => hub.EditLayout(_ => section.ShowNames = false), ticked: section.ShowNames == false);
            var broken = hub.Items.Where(i => i.SectionId == section.Id && i.Missing).ToList();
            if (broken.Count > 0)
                menu.Item(L.F($"Ocultar accesos rotos ({broken.Count})"), () =>
                    TakeOut(hub, section, broken, broken.Count == 1 ? L.T("1 acceso roto oculto. El archivo sigue en su carpeta") : L.F($"{broken.Count} accesos rotos ocultos. Los archivos siguen en su carpeta")));
            var hidden = hub.Data.Items.Where(i => i.Value.Hidden && section.Folders.Any(f => string.Equals("item:" + f.TrimEnd('\\'), Path.GetDirectoryName(i.Key[5..]) is { } d ? "item:" + d : "", StringComparison.OrdinalIgnoreCase))).ToList();
            // What is no longer on the disk cannot come back.
            var gone = Layout.Gone(section).Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
            if (hidden.Count + gone.Count > 0)
            {
                var back = menu.Item(L.F($"Recuperar lo que quitaste ({hidden.Count + gone.Count})"));
                foreach (var path in gone.Take(20)) back.Item(TitleOf(path), () => hub.EditLayout(s => Layout.Recover(s, hub.Data, section.Id, path))).ToolTip = path;
                foreach (var (id, o) in hidden.Take(20)) back.Item(TitleOf(id[5..]), () => { o.Hidden = false; hub.EditLayout(_ => { }); });
                if (hidden.Count + gone.Count > 1)
                {
                    back.Line();
                    back.Item(L.T("Recuperar todo"), () => hub.EditLayout(s => { foreach (var (_, o) in hidden) o.Hidden = false; gone.ForEach(p => Layout.Recover(s, hub.Data, section.Id, p)); }));
                }
            }
        }
        if (!BarPage.Suits(section)) menu.Line();
        menu.Item(L.T("Cambiar nombre…"), () => Ask.Text(desk, L.T("Cambiar nombre"), L.T("Nombre de la pestaña"), section.Name, L.T("Guardar"), name => hub.EditLayout(_ => section.Name = name)));
        var signs = menu.Item(L.T("Icono de la pestaña"));
        foreach (var (id, name, data) in Signs.All) signs.Item(L.T(name), () => hub.EditLayout(_ => section.Icon = id), ticked: Signs.IdFor(section) == id, sign: data);
        var alone = section.DockId != "main";
        var place = menu.Item(L.T("Dónde está"));
        place.Item(L.T("Dentro del hub"), () => Place(hub, section, alone: false), ticked: !alone);
        place.Item(L.T("Aparte, en su propia barra"), () => Place(hub, section, alone: true), CanLeave(hub, section), ticked: alone);
        if (!alone)
        {
            place.Line();
            place.Item(L.T("Mover antes"), () => hub.EditLayout(s => Step(s, section, -1)));
            place.Item(L.T("Mover después"), () => hub.EditLayout(s => Step(s, section, 1)));
        }
        menu.Line();
        menu.Item(L.T("Eliminar pestaña…"), () => Ask.Confirm(desk, L.F($"¿Eliminar «{section.Name}»?"), BarPage.Suits(section) ? L.T("Se borrará para siempre todo lo que hay escrito en ella.") : L.T("Los archivos, programas y juegos no se borran; solo desaparece la pestaña."), L.T("Eliminar"), () => hub.RemoveSection(section.Id)),
            hub.Settings.Sections.Count > 1);
        return menu;
    }

    /// <summary>Moves a section past the next one that shares its bar.</summary>
    public static void Step(HubSettings settings, HubSection section, int by)
    {
        var at = settings.Sections.IndexOf(section);
        for (var i = at + by; i >= 0 && i < settings.Sections.Count; i += by)
            if (settings.Sections[i].DockId == section.DockId) { Layout.MoveSection(settings, section.Id, i - at); return; }
    }

    /// <summary>Files dropped on a section, or chosen for it.</summary>
    public static void Receive(Desk desk, HubSection section, IReadOnlyList<string> files)
    {
        var hub = desk.Hub;
        if (section.Kind == SectionKind.Items)
        {
            var added = hub.AddPaths(section.Id, files);
            hub.Notify(added switch { 0 => L.F($"Ya estaba en {section.Name}"), 1 => L.F($"Añadido a {section.Name}"), _ => L.F($"{added} añadidos a {section.Name}") });
            return;
        }
        if (section.Kind != SectionKind.Games) return;
        var programs = files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".lnk" or ".url" or ".bat").ToList();
        if (programs.Count == 0) { hub.Notify(L.T("Para añadir un juego, suelta su programa o su acceso directo")); return; }
        foreach (var file in programs) _ = AddGameAsync(desk, file, choose: programs.Count == 1);
    }

    private static async Task AddGameAsync(Desk desk, string file, bool choose)
    {
        var hub = desk.Hub;
        var title = TitleOf(file);
        var id = hub.AddManual(title, file, null);
        hub.Notify(L.F($"{title} añadido. Buscando su carátula…"));
        try
        {
            if (hub.Find(id) is not { } game) return;
            hub.Data.CoverSearched.Add(id);
            if (await hub.FindArtworkAsync(game)) return;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or System.Text.Json.JsonException) { return; }
        // No exact match: let the user pick among the candidates.
        if (choose && hub.Find(id) is { } added) new CoverPicker(desk, added).Present();
    }

    public static string[]? PickFiles(string filter, string? start = null)
    {
        // Shortcuts are added as they are, with their arguments and icon.
        var dialog = new OpenFileDialog { Filter = filter, Multiselect = true, DereferenceLinks = false, Title = L.T("Elige qué añadir"), InitialDirectory = start ?? "" };
        return dialog.ShowDialog() == true ? dialog.FileNames : null;
    }

    public static string? PickFolder(string? start = null)
    {
        var dialog = new OpenFolderDialog { Title = L.T("Elige una carpeta"), InitialDirectory = start ?? "" };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public static string? PickImage()
    {
        var dialog = new OpenFileDialog { Filter = ImageFiles, Title = L.T("Elige una imagen") };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
