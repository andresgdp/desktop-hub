namespace GameHub.Core;

/// <summary>Edits to sections and docks, in memory; the caller saves. No file is ever touched.</summary>
public static class Layout
{
    private const string Main = "main";

    // Where a separated section goes: the first of these not taken by another dock.
    private static readonly (DockEdge Edge, int Align)[] Spots =
    [
        (DockEdge.Left, 1), (DockEdge.Right, 1), (DockEdge.Top, 1), (DockEdge.Bottom, 0), (DockEdge.Bottom, 2),
        (DockEdge.Top, 0), (DockEdge.Top, 2), (DockEdge.Left, 0), (DockEdge.Left, 2), (DockEdge.Right, 0), (DockEdge.Right, 2),
    ];

    public static void Ensure(HubSettings s)
    {
        if (!s.SettledLayout)
        {
            if (!s.Sections.Any(x => x.Kind == SectionKind.Games)) s.Sections.Add(Games());
            s.SettledLayout = true;
        }
        Tidy(s);
    }

    public static HubSection AddSection(HubSettings s, string name, string dockId = Main, SectionKind kind = SectionKind.Items)
    {
        var section = new HubSection
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = string.IsNullOrWhiteSpace(name) ? L.T("Nueva sección") : name.Trim(),
            Kind = kind,
            DockId = s.Docks.Any(d => d.Id == dockId) ? dockId : Main,
        };
        s.Sections.Add(section);
        return section;
    }

    public static void RemoveSection(HubSettings s, string id)
    {
        if (s.Sections.Count <= 1 || Find(s, id) is not { } section) return;
        s.Sections.Remove(section);
        Tidy(s);
    }

    public static void MoveSection(HubSettings s, string id, int by)
    {
        if (Find(s, id) is { } section) Move(s.Sections, s.Sections.IndexOf(section), by);
    }

    public static DockConfig Separate(HubSettings s, string sectionId)
    {
        var section = Find(s, sectionId) ?? throw new ArgumentException("Unknown section.", nameof(sectionId));
        var dock = s.Docks.FirstOrDefault(d => d.Id == sectionId);
        if (dock is null)
        {
            var from = s.Docks.FirstOrDefault(d => d.Id == section.DockId)
                ?? s.Docks.FirstOrDefault(d => d.Id == Main)
                ?? new DockConfig { Id = Main };
            var (edge, align) = Spots.FirstOrDefault(p => !s.Docks.Any(d => d.Edge == p.Edge && d.Align == p.Align), Spots[0]);
            dock = new DockConfig
            {
                Id = sectionId, Edge = edge, Align = align,
                Size = from.Size, Gap = from.Gap, Shape = from.Shape, Widgets = [],
            };
            s.Docks.Add(dock);
        }
        section.DockId = dock.Id;
        Tidy(s);
        return dock;
    }

    public static void Join(HubSettings s, string sectionId)
    {
        if (Find(s, sectionId) is not { } section) return;
        section.DockId = Main;
        Tidy(s);
    }

    /// <summary>Returns how many paths were added. Adding a hidden item brings it back.</summary>
    public static int AddPaths(HubSettings s, HubData data, string sectionId, IEnumerable<string> paths)
    {
        if (Find(s, sectionId) is not { Kind: SectionKind.Items } section) return 0;
        var added = 0;
        foreach (var entry in paths)
        {
            if (SectionScanner.Normalize(entry) is not { } path) continue;
            if (data.Items.TryGetValue(SectionScanner.IdOf(path), out var o)) o.Hidden = false;
            section.Removed.RemoveAll(p => Same(p, path));
            if (section.Items.Any(p => Same(p, path))) continue;
            section.Items.Add(path);
            added++;
        }
        return added;
    }

    public static void RemoveItem(HubSettings s, HubItem item)
    {
        if (Find(s, item.SectionId) is not { } section) return;
        section.Items.RemoveAll(p => Same(p, item.Path));
        section.Order.RemoveAll(id => SameId(id, item.Id));
        // A folder would list it again, so the section has to remember it.
        if ((!item.AddedByHand || ComesFromFolder(section, item.Path)) && !section.Removed.Any(p => Same(p, item.Path))) section.Removed.Add(item.Path);
    }

    /// <summary>Takes an item out of its section and puts it in another one. The file stays where it is.</summary>
    public static bool SendItem(HubSettings s, HubData data, HubItem item, string sectionId)
    {
        if (sectionId == item.SectionId || Find(s, sectionId) is not { Kind: SectionKind.Items } to) return false;
        RemoveItem(s, item);
        // Its own folder may be the one that lists it there.
        var back = to.Removed.RemoveAll(p => Same(p, item.Path)) > 0;
        if (!back || !ComesFromFolder(to, item.Path)) AddPaths(s, data, sectionId, [item.Path]);
        return true;
    }

    /// <summary>
    /// Moves one thing of a section, given the ids as they are shown, and keeps the whole order from then on.
    /// Works the same for items and games.
    /// </summary>
    public static void Arrange(HubSettings s, string sectionId, IEnumerable<string> shown, string id, int by)
    {
        if (Find(s, sectionId) is not { } section) return;
        var order = shown.ToList();
        var at = order.FindIndex(x => SameId(x, id));
        if (at < 0) return;
        Move(order, at, by);
        // What is not shown now, such as a file of an unplugged drive, keeps its place after the one before it.
        for (var i = 0; i < section.Order.Count; i++)
        {
            var away = section.Order[i];
            if (order.Any(x => SameId(x, away))) continue;
            order.Insert(i == 0 ? 0 : order.FindIndex(x => SameId(x, section.Order[i - 1])) + 1, away);
        }
        section.Order = order;
    }

    /// <summary>
    /// Puts a list that comes in automatic order in the one the user arranged. What is new goes at the end,
    /// or at the beginning when <paramref name="first"/> says so.
    /// </summary>
    public static List<T> InOrder<T>(IEnumerable<T> automatic, HubSection section, Func<T, string> id, Func<T, bool> first)
    {
        if (section.Order.Count == 0) return automatic.ToList();
        var places = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in section.Order) places.TryAdd(x, places.Count);
        return automatic.OrderBy(x => places.TryGetValue(id(x), out var at) ? at : first(x) ? -1 : int.MaxValue).ToList();
    }

    /// <summary>Pins an item to the beginning, or lets it go, also where the user arranged the order.</summary>
    public static void Pin(HubSettings s, HubData data, HubItem item, bool pinned)
    {
        data.ItemFor(item.Id).Pinned = pinned;
        if (pinned) foreach (var section in s.Sections) section.Order.RemoveAll(id => SameId(id, item.Id));
    }

    // The names that the hub itself gives to tabs.
    private static readonly string[] Given = ["Juegos", "Programas", "Tablero", "Tareas", "Documentos", "Descargas", "Escritorio", "Imágenes", "Música", "Vídeos"];

    /// <summary>Puts in the language in use the tabs that still have a name given by the hub. Those named by the user stay.</summary>
    public static void Translate(HubSettings s)
    {
        foreach (var given in Given)
        {
            var names = L.Everywhere(given).ToHashSet();
            foreach (var section in s.Sections.Where(x => names.Contains(x.Name))) section.Name = L.T(given);
        }
    }

    /// <summary>The name in Spanish of a tab named by the hub; any other name as it is.</summary>
    public static string Original(string name) => Given.FirstOrDefault(g => L.T(g) == name) ?? name;

    private static HubSection Games() => new() { Id = "games", Name = L.T("Juegos"), Kind = SectionKind.Games };

    private static HubSection? Find(HubSettings s, string id) => s.Sections.FirstOrDefault(x => x.Id == id);

    private static void Tidy(HubSettings s)
    {
        if (!s.Docks.Any(d => d.Id == Main)) s.Docks.Insert(0, new DockConfig { Id = Main });
        if (s.Sections.Count == 0) s.Sections.Add(Games());

        var docks = s.Docks.Select(d => d.Id).ToHashSet();
        foreach (var section in s.Sections)
            if (!docks.Contains(section.DockId)) section.DockId = Main;
        s.Docks.RemoveAll(d => d.Id != Main && !s.Sections.Any(x => x.DockId == d.Id));

        if (!s.Sections.Any(x => x.Visible)) s.Sections[0].Visible = true;
    }

    private static void Move<T>(List<T> list, int from, int by)
    {
        var to = (int)Math.Clamp((long)from + by, 0, list.Count - 1);
        var value = list[from];
        list.RemoveAt(from);
        list.Insert(to, value);
    }

    private static bool Same(string entry, string path) =>
        string.Equals(SectionScanner.Normalize(entry) ?? entry, path, StringComparison.OrdinalIgnoreCase);

    private static bool SameId(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool ComesFromFolder(HubSection section, string path)
    {
        var parent = Path.GetDirectoryName(path);
        if (parent is null || !section.Folders.Any(f => Same(f, Path.TrimEndingDirectorySeparator(parent)))) return false;
        return Directory.Exists(path) ? section.ShowFolders : File.Exists(path) && SectionScanner.IsListed(path);
    }
}
