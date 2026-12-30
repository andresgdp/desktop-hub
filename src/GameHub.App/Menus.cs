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
    private const string ImageFiles = "Imágenes|*.png;*.jpg;*.jpeg;*.ico;*.bmp|Todos los archivos|*.*";

    public const string ProgramFiles = "Programas|*.exe;*.lnk;*.url;*.bat";

    /// <summary>The kinds of tab one can create, each with the name it starts with.</summary>
    public static void Kinds(ItemsControl menu, Action<SectionKind, string> chosen)
    {
        foreach (var (kind, text, name, sign) in new[]
        {
            (SectionKind.Items, "Archivos y programas", "Nueva pestaña", "carpeta"),
            (SectionKind.Board, "Tablero: notas, claves y dibujos", "Tablero", "tablero"),
            (SectionKind.Tasks, "Lista de tareas", "Tareas", "tareas"),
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
        Kinds(menu.Item("Nueva pestaña"), chosen);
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
        menu.Item("Abrir", () => { if (ItemLauncher.Open(item) is { } error) hub.Notify(error); }, !item.Missing);
        menu.Item("Mostrar en su carpeta", () => { if (ItemLauncher.Reveal(item) is { } error) hub.Notify(error); });
        menu.Line();
        var others = hub.Settings.Sections.Where(s => s.Kind == SectionKind.Items && s.Id != item.SectionId).ToList();
        if (others.Count > 0)
        {
            var move = menu.Item("Mover a");
            var add = menu.Item("Añadir también a");
            foreach (var other in others)
            {
                move.Item(other.Name, () =>
                {
                    hub.EditLayout(s => Layout.SendItem(s, hub.Data, item, other.Id));
                    hub.Notify($"{item.Title} ahora está en {other.Name}");
                }, sign: Signs.For(other));
                add.Item(other.Name, () => hub.AddPaths(other.Id, [item.Path]), sign: Signs.For(other));
            }
        }
        menu.Item(section is null ? "Quitar" : $"Quitar de {section.Name}", () =>
        {
            hub.EditLayout(s => Layout.RemoveItem(s, item));
            hub.Notify($"{item.Title} ya no está aquí. El archivo sigue en su sitio");
        });
        menu.Line();
        menu.Item("Cambiar nombre…", () => Ask.Text(desk, "Cambiar nombre", "Solo cambia aquí; el archivo no se toca.", item.Title, "Guardar", name => hub.EditItem(item.Id, o => o.Title = name)));
        var icon = menu.Item("Icono");
        icon.Item("Elegir una imagen…", () => { if (PickImage() is { } file) hub.EditItem(item.Id, o => o.Icon = file); });
        icon.Item("Volver al original", () => hub.EditItem(item.Id, o => o.Icon = null), item.CustomIcon is not null);
        menu.Item(item.Pinned ? "Dejar de fijar" : "Fijar al principio", () => hub.EditLayout(s => Layout.Pin(s, hub.Data, item, !item.Pinned)));
        if (section is not null) { Steps(menu, hub, section, item.Id); SortBy(menu, hub, section); }
        return menu;
    }

    /// <summary>Sorts a whole section. Choosing any of these replaces the order made by hand.</summary>
    public static void SortBy(ItemsControl menu, Hub hub, HubSection section)
    {
        var byHand = section.Order.Count > 0;
        var sorts = menu.Item("Ordenar por");
        if (section.Kind == SectionKind.Games)
        {
            foreach (var (name, sort) in new[] { ("Jugados recientemente", SortMode.Recent), ("Nombre", SortMode.Name), ("Más jugados", SortMode.MostPlayed) })
                sorts.Item(name, () => { hub.EditLayout(s => { s.Sort = sort; section.Order.Clear(); }); hub.Rebuild(); }, ticked: !byHand && hub.Settings.Sort == sort);
        }
        else
        {
            foreach (var (name, sort) in new[] { ("Automático", ItemSort.Auto), ("Nombre", ItemSort.Name), ("Fecha: más recientes primero", ItemSort.Newest), ("Fecha: más antiguos primero", ItemSort.Oldest), ("Tipo de archivo", ItemSort.Type) })
                sorts.Item(name, () => hub.EditLayout(_ => { section.Sort = sort; section.Order.Clear(); }), ticked: !byHand && section.Sort == sort);
        }
        if (byHand) sorts.Item("A mano", enabled: false, ticked: true);
    }

    /// <summary>The same as dragging a tile, one place at a time.</summary>
    private static void Steps(ItemsControl menu, Hub hub, HubSection section, string id)
    {
        var shown = hub.Shown(section);
        var at = shown.IndexOf(id);
        if (at < 0) return;
        void By(int by) => hub.EditLayout(s => Layout.Arrange(s, section.Id, hub.Shown(section), id, by));
        menu.Item("Mover antes", () => By(-1), at > 0);
        menu.Item("Mover después", () => By(1), at < shown.Count - 1);
    }

    public static ContextMenu Game(Desk desk, HubGame game, HubSection? section = null)
    {
        var hub = desk.Hub;
        var menu = Ui.Menu();
        var running = hub.IsRunning(game.Id);
        menu.Item(Text.Action(game, running), () => { if (game.State == InstallState.Broken) desk.OpenLibrary(game.Id); else hub.Launch(game); }, !running);
        menu.Item(game.Favorite ? "Quitar de favoritos" : "Marcar como favorito", () => hub.Edit(game.Id, o => o.Favorite = !game.Favorite));
        menu.Line();
        menu.Item("Elegir carátula…", () => new CoverPicker(desk, game).Present());
        menu.Item("Cambiar nombre…", () => Ask.Text(desk, "Cambiar nombre", "Así aparecerá el juego.", game.Title, "Guardar", name => hub.Edit(game.Id, o => o.Title = name)));
        menu.Item("Más opciones en la biblioteca", () => desk.OpenLibrary(game.Id));
        if (section is not null) { Steps(menu, hub, section, game.Id); SortBy(menu, hub, section); }
        menu.Line();
        if (game.IsManual) menu.Item("Quitar juego", () => hub.RemoveManual(game.Id));
        else menu.Item("Ocultar", () => { hub.Edit(game.Id, o => o.Hidden = true); hub.Notify($"{game.Title} está oculto. Puedes recuperarlo en la biblioteca"); });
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
            menu.Item("Añadir juego…", () => { if (PickFiles(ProgramFiles) is { } files) Receive(desk, section, files); });
            return;
        }
        OpenFolders(menu, desk, section);
        menu.Item("Añadir archivos o programas…", () => { if (PickFiles("Todos los archivos|*.*", FolderOf(section)) is { } files) Receive(desk, section, files); });
        menu.Item("Añadir el acceso a una carpeta…", () => { if (PickFolder(FolderOf(section)) is { } folder) Receive(desk, section, [folder]); });
        menu.Item(section.Folders.Count > 0 ? "Mostrar aquí también otra carpeta…" : "Mostrar aquí lo que hay en una carpeta…", () =>
        {
            if (PickFolder(FolderOf(section)) is { } folder) desk.Hub.EditLayout(_ => { if (!section.Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) section.Folders.Add(folder); });
        });
    }

    /// <summary>Opens in Explorer the folders a section shows, to tidy the real files.</summary>
    private static void OpenFolders(ItemsControl menu, Desk desk, HubSection section)
    {
        void Open(string folder) { if (ItemLauncher.OpenFolder(folder) is { } error) desk.Hub.Notify(error); }
        if (section.Folders.Count == 0) return;
        if (section.Folders is [var only]) menu.Item($"Ir a la carpeta «{NameOf(only)}»", () => Open(only)).ToolTip = only;
        else
        {
            var all = menu.Item("Ir a la carpeta");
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
                var folders = menu.Item("Dejar de mostrar la carpeta");
                foreach (var folder in section.Folders.ToList()) folders.Item(folder, () => hub.EditLayout(_ => section.Folders.Remove(folder)));
                menu.Item("Mostrar también subcarpetas", () => hub.EditLayout(_ => section.ShowFolders = !section.ShowFolders), ticked: section.ShowFolders);
            }
            var names = menu.Item("Nombres bajo los iconos");
            names.Item("Automático", () => hub.EditLayout(_ => section.ShowNames = null), ticked: section.ShowNames is null);
            names.Item("Siempre", () => hub.EditLayout(_ => section.ShowNames = true), ticked: section.ShowNames == true);
            names.Item("Nunca", () => hub.EditLayout(_ => section.ShowNames = false), ticked: section.ShowNames == false);
            var broken = hub.Items.Where(i => i.SectionId == section.Id && i.Missing).ToList();
            if (broken.Count > 0)
                menu.Item($"Ocultar accesos rotos ({broken.Count})", () =>
                {
                    hub.EditLayout(s => { foreach (var item in broken) Layout.RemoveItem(s, item); });
                    hub.Notify(broken.Count == 1 ? "1 acceso roto oculto. El archivo sigue en su carpeta" : $"{broken.Count} accesos rotos ocultos. Los archivos siguen en su carpeta");
                });
            var hidden = hub.Data.Items.Where(i => i.Value.Hidden && section.Folders.Any(f => string.Equals("item:" + f.TrimEnd('\\'), Path.GetDirectoryName(i.Key[5..]) is { } d ? "item:" + d : "", StringComparison.OrdinalIgnoreCase))).ToList();
            var gone = hidden.Count + section.Removed.Count;
            if (gone > 0) menu.Item($"Recuperar lo que quitaste ({gone})", () => { foreach (var (_, o) in hidden) o.Hidden = false; hub.EditLayout(_ => section.Removed.Clear()); });
        }
        if (!BarPage.Suits(section)) menu.Line();
        menu.Item("Cambiar nombre…", () => Ask.Text(desk, "Cambiar nombre", "Nombre de la pestaña", section.Name, "Guardar", name => hub.EditLayout(_ => section.Name = name)));
        var signs = menu.Item("Icono de la pestaña");
        foreach (var (id, name, data) in Signs.All) signs.Item(name, () => hub.EditLayout(_ => section.Icon = id), ticked: Signs.IdFor(section) == id, sign: data);
        var alone = section.DockId != "main";
        var place = menu.Item("Dónde está");
        place.Item("Dentro del hub", () => Place(hub, section, alone: false), ticked: !alone);
        place.Item("Aparte, en su propia barra", () => Place(hub, section, alone: true), CanLeave(hub, section), ticked: alone);
        if (!alone)
        {
            place.Line();
            place.Item("Mover antes", () => hub.EditLayout(s => Step(s, section, -1)));
            place.Item("Mover después", () => hub.EditLayout(s => Step(s, section, 1)));
        }
        menu.Line();
        menu.Item("Eliminar pestaña…", () => Ask.Confirm(desk, $"¿Eliminar «{section.Name}»?", BarPage.Suits(section) ? "Se borrará para siempre todo lo que hay escrito en ella." : "Los archivos, programas y juegos no se borran; solo desaparece la pestaña.", "Eliminar", () => hub.RemoveSection(section.Id)),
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
            hub.Notify(added switch { 0 => $"Ya estaba en {section.Name}", 1 => $"Añadido a {section.Name}", _ => $"{added} añadidos a {section.Name}" });
            return;
        }
        if (section.Kind != SectionKind.Games) return;
        var programs = files.Where(f => Path.GetExtension(f).ToLowerInvariant() is ".exe" or ".lnk" or ".url" or ".bat").ToList();
        if (programs.Count == 0) { hub.Notify("Para añadir un juego, suelta su programa o su acceso directo"); return; }
        foreach (var file in programs) _ = AddGameAsync(desk, file, choose: programs.Count == 1);
    }

    private static async Task AddGameAsync(Desk desk, string file, bool choose)
    {
        var hub = desk.Hub;
        var title = TitleOf(file);
        var id = hub.AddManual(title, file, null);
        hub.Notify($"{title} añadido. Buscando su carátula…");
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
        var dialog = new OpenFileDialog { Filter = filter, Multiselect = true, DereferenceLinks = false, Title = "Elige qué añadir", InitialDirectory = start ?? "" };
        return dialog.ShowDialog() == true ? dialog.FileNames : null;
    }

    public static string? PickFolder(string? start = null)
    {
        var dialog = new OpenFolderDialog { Title = "Elige una carpeta", InitialDirectory = start ?? "" };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public static string? PickImage()
    {
        var dialog = new OpenFileDialog { Filter = ImageFiles, Title = "Elige una imagen" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
