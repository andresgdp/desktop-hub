using GameHub.Core;
using GameHub.Tests.Detection;

namespace GameHub.Tests;

public class SectionTests
{
    private static HubSection Section(string id = "s", string[]? folders = null, string[]? items = null) =>
        new() { Id = id, Name = id, Folders = [.. folders ?? []], Items = [.. items ?? []] };

    private static HubItem Item(
        string title, ItemLook look = ItemLook.Icon, int day = 1, string section = "s", bool folder = false) => new()
    {
        Id = "item:" + title.ToLowerInvariant(), Title = title, SectionId = section, Path = @"C:\none\" + title,
        Look = look, IsFolder = folder, Modified = new DateTimeOffset(2026, 1, day, 0, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void Folders_give_listed_types_at_the_top_level()
    {
        using var box = new Sandbox();
        var docs = box.Folder("Docs");
        box.File(@"Docs\CV__Ana   2026.pdf");
        box.File(@"Docs\Mi_Editor.exe - Acceso directo.url");
        var exe = box.File(@"Docs\tool.EXE");
        box.File(@"Docs\arranque.bat");
        box.File(@"Docs\~$CV.docx");
        box.File(@"Docs\desktop.ini");
        box.File(@"Docs\raro.xyz");
        box.File(@"Docs\v1.2\deep.pdf");
        File.SetAttributes(box.File(@"Docs\hidden.pdf"), FileAttributes.Hidden);
        File.SetAttributes(box.File(@"Docs\system.pdf"), FileAttributes.System);

        var result = SectionScanner.Scan([Section(folders: [docs, docs + @"\"])]);

        Assert.Empty(result.Errors);
        Assert.Equal(["CV Ana 2026", "Mi Editor", "arranque", "tool"], result.Items.Select(i => i.Title).Order(StringComparer.Ordinal));
        var cv = Assert.Single(result.Items, i => i.Title == "CV Ana 2026");
        Assert.Equal(("item:" + cv.Path.ToLowerInvariant(), ItemLook.Page, "s"), (cv.Id, cv.Look, cv.SectionId));
        Assert.Null(cv.IconSource);
        var tool = Assert.Single(result.Items, i => i.Title == "tool");
        Assert.Equal((exe, ItemLook.Icon, false), (tool.IconSource, tool.Look, tool.AddedByHand));

        var section = Section(folders: [docs]);
        section.ShowFolders = true;
        var sub = Assert.Single(SectionScanner.Scan([section]).Items, i => i.IsFolder);
        Assert.Equal(("v1.2", ItemLook.Icon), (sub.Title, sub.Look));
    }

    [Fact]
    public void Paths_added_by_hand_take_any_type_and_survive_deletion()
    {
        using var box = new Sandbox();
        var odd = box.File(@"Docs\raro.xyz");
        var pdf = box.File(@"Docs\a.pdf");
        var folder = box.Folder("Proyecto v2.0");
        var gone = box.At("gone.pdf");

        var result = SectionScanner.Scan(
        [
            Section(folders: [box.At("Docs")], items: [odd, gone, folder, pdf, pdf.ToUpperInvariant()]),
            Section("other", items: [pdf]),
            new HubSection { Id = "games", Name = "Juegos", Kind = SectionKind.Games, Items = [pdf] },
        ]);

        Assert.Empty(result.Errors);
        var mine = result.Items.Where(i => i.SectionId == "s").ToList();
        Assert.Equal(["raro", "gone", "Proyecto v2.0", "a"], mine.Select(i => i.Title));
        Assert.All(mine, i => Assert.True(i.AddedByHand));
        Assert.True(mine[1].Missing);
        Assert.True(mine[2].IsFolder);
        Assert.Equal(5, result.Items.Count);
    }

    [Fact]
    public void Shortcuts_report_icon_and_broken_targets()
    {
        using var box = new Sandbox();
        var target = box.File(@"Apps\app.exe");
        box.Lnk("viva", target);
        box.Lnk("carpeta", box.Folder("Apps"));
        box.Lnk("rota", box.At(@"Apps\gone.exe"));
        var icon = box.File(@"Apps\app.ico");
        box.Lnk("con icono", target, icon: icon);

        var items = SectionScanner.Scan([Section(folders: [box.Games])]).Items.ToDictionary(i => i.Title);

        Assert.Equal(target, items["viva"].IconSource, ignoreCase: true);
        Assert.False(items["viva"].Missing);
        Assert.Equal(icon, items["con icono"].IconSource, ignoreCase: true);
        Assert.False(items["carpeta"].Missing);
        Assert.Null(items["carpeta"].IconSource);
        Assert.True(items["rota"].Missing);
        Assert.Null(items["rota"].IconSource);
    }

    [Fact]
    public void Bad_folders_paths_and_shortcuts_are_reported_not_thrown()
    {
        using var box = new Sandbox();
        var bad = box.File(@"Games Folder\mala.lnk", "not a shortcut");
        var result = SectionScanner.Scan([Section(folders: [box.Games, box.At("nada")], items: ["relativo.txt", bad])]);

        Assert.Equal(3, result.Errors.Count);
        Assert.Equal("mala", Assert.Single(result.Items).Title);
    }

    [Fact]
    public void Merge_applies_overrides_and_drops_hidden()
    {
        using var box = new Sandbox();
        var icon = box.File("icon.png");
        var data = new HubData();
        data.Items["item:a"] = new ItemOverride { Title = " Árbol ", Pinned = true, Icon = icon };
        data.ItemFor("item:b").Hidden = true;
        data.ItemFor("item:c").Icon = box.At("no.png");

        var merged = ItemLibrary.Merge([Item("a"), Item("b"), Item("c")], data);

        Assert.Equal(["Árbol", "c"], merged.Select(i => i.Title));
        Assert.Equal((true, icon), (merged[0].Pinned, merged[0].CustomIcon));
        Assert.Null(merged[1].CustomIcon);
    }

    [Fact]
    public void Section_order_is_pinned_by_hand_folders_then_date_or_name()
    {
        var zeta = Item("Zeta") with { AddedByHand = true };
        var mano = Item("Mano") with { AddedByHand = true };
        HubItem[] items =
        [
            Item("viejo", ItemLook.Page, 1), mano, Item("nuevo", ItemLook.Page, 5), zeta,
            Item("Carpeta", folder: true), Item("fijo", ItemLook.Page) with { Pinned = true },
            Item("medio", ItemLook.Page, 3), Item("Beta", ItemLook.Page, 2), Item("ajeno", section: "x"),
        ];
        var section = Section(items: [zeta.Path, mano.Path]);
        List<string> Titles(IEnumerable<HubItem> list) => ItemLibrary.InSection(list, section).Select(i => i.Title).ToList();

        // Five of eight are pages: newest first.
        Assert.Equal(["fijo", "Zeta", "Mano", "Carpeta", "nuevo", "medio", "Beta", "viejo"], Titles(items));
        // Mostly programs: by name.
        Assert.Equal(["Ábaco", "beta", "Cero"], Titles([Item("Cero", ItemLook.Page, 9), Item("beta"), Item("Ábaco")]));
    }

    [Fact]
    public void A_chosen_sort_keeps_pinned_first_and_broken_last()
    {
        HubItem[] items =
        [
            Item("b.pdf", day: 2), Item("a.txt", day: 3), Item("c.pdf", day: 1), Item("z", day: 4, folder: true),
            Item("fijo.txt", day: 1) with { Pinned = true }, Item("0.lnk", day: 9) with { Missing = true },
        ];
        // An item added by hand has no privilege once a sort is chosen.
        var section = Section(items: [items[2].Path]);
        string Sorted(ItemSort sort)
        {
            section.Sort = sort;
            return string.Join(" ", ItemLibrary.InSection(items, section).Select(i => i.Title));
        }

        Assert.Equal("fijo.txt z a.txt b.pdf c.pdf 0.lnk", Sorted(ItemSort.Name));
        Assert.Equal("fijo.txt z a.txt b.pdf c.pdf 0.lnk", Sorted(ItemSort.Newest));
        Assert.Equal("fijo.txt c.pdf b.pdf a.txt z 0.lnk", Sorted(ItemSort.Oldest));
        Assert.Equal("fijo.txt z b.pdf c.pdf a.txt 0.lnk", Sorted(ItemSort.Type));
    }

    [Fact]
    public void Search_needs_every_word_and_prefers_title_starts()
    {
        var cv = Item("Hoja de vida Inglés");
        HubItem[] items =
        [
            Item("Mi inglés"), cv, cv with { SectionId = "otra", Path = cv.Path.ToUpperInvariant() }, Item("Inglés básico"),
        ];
        List<string> Titles(string text) => ItemLibrary.Search(items, text).Select(i => i.Title).ToList();

        Assert.Equal(["Inglés básico", "Hoja de vida Inglés", "Mi inglés"], Titles("INGLES"));
        Assert.Equal(["Hoja de vida Inglés"], Titles("  vida   ingles "));
        Assert.Empty(Titles("vida francés"));
        Assert.Equal(3, Titles("").Count);
    }

    [Fact]
    public void Launcher_refuses_without_starting_anything()
    {
        using var box = new Sandbox();
        var item = Item("x") with { Path = box.File("virus.xyz") };
        Assert.NotNull(ItemLauncher.Open(item));
        Assert.NotNull(ItemLauncher.Open(item with { Path = box.At("no.pdf"), AddedByHand = true }));
        Assert.NotNull(ItemLauncher.Open(item with { Path = "https://example.com", AddedByHand = true }));
        Assert.NotNull(ItemLauncher.Open(item with { Path = box.File("m.lnk"), Missing = true }));
        Assert.NotNull(ItemLauncher.Reveal(item with { Path = box.At("no.pdf") }));
    }

    [Fact]
    public void Reveal_quotes_only_the_path()
    {
        Assert.Equal("/select,\"C:\\Mis docs\\CV, Ana.pdf\"", ItemLauncher.RevealArguments(@"C:\Mis docs\CV, Ana.pdf"));
        Assert.Throws<ArgumentException>(() => ItemLauncher.RevealArguments("a\"b"));
    }
}
