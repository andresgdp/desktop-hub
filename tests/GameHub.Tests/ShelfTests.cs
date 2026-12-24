using GameHub.Core;
using GameHub.Tests.Detection;

namespace GameHub.Tests;

public class ShelfTests
{
    private static ShelfItem Item(
        string id, string title, ShelfSection section = ShelfSection.Work, string? group = null, int day = 1) => new()
    {
        Id = id, Title = title, Section = section, Group = group, Path = @"C:\none\" + id,
        Modified = new DateTimeOffset(2026, 1, day, 0, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void Scans_only_listed_types_at_the_top_level()
    {
        using var box = new Sandbox();
        var work = box.Folder("Work");
        var docs = box.Folder("Docs");
        box.File(@"Work\Mi_Editor.exe - Acceso directo.url");
        var exe = box.File(@"Work\tool.EXE");
        box.File(@"Work\notes.txt");
        box.File(@"Work\sub\deep.exe");
        box.File(@"Docs\CV__Ana   2026.pdf");
        box.File(@"Docs\~$CV.docx");
        box.File(@"Docs\desktop.ini");
        box.File(@"Docs\script.bat");
        box.File(@"Docs\sub\deep.pdf");
        File.SetAttributes(box.File(@"Docs\hidden.pdf"), FileAttributes.Hidden);
        File.SetAttributes(box.File(@"Docs\system.pdf"), FileAttributes.System);

        var result = ShelfScanner.Scan(new HubSettings
        {
            WorkFolder = work,
            DocumentFolders = [new() { Name = "Hoja de vida", Path = docs }, new() { Name = "Repetida", Path = docs }],
        });

        Assert.Empty(result.Errors);
        Assert.Equal(["CV Ana 2026", "Mi Editor", "tool"], result.Items.Select(i => i.Title).Order(StringComparer.Ordinal));
        var doc = Assert.Single(result.Items, i => i.Section == ShelfSection.Documents);
        Assert.Equal("Hoja de vida", doc.Group);
        Assert.Equal("doc:" + doc.Path.ToLowerInvariant(), doc.Id);
        var tool = Assert.Single(result.Items, i => i.Title == "tool");
        Assert.Equal("work:" + exe.ToLowerInvariant(), tool.Id);
        Assert.Equal(exe, tool.IconSource);
        Assert.Null(Assert.Single(result.Items, i => i.Title == "Mi Editor").IconSource);
    }

    [Fact]
    public void Shortcuts_report_their_target()
    {
        using var box = new Sandbox();
        var target = box.File(@"Apps\app.exe");
        box.Lnk("viva", target);
        box.Lnk("carpeta", box.Folder("Apps"));
        box.Lnk("rota", box.At(@"Apps\gone.exe"));

        var items = ShelfScanner.Scan(new HubSettings { WorkFolder = box.Games }).Items.ToDictionary(i => i.Title);

        Assert.Equal(target, items["viva"].IconSource, ignoreCase: true);
        Assert.False(items["viva"].Missing);
        Assert.False(items["carpeta"].Missing);
        Assert.Null(items["carpeta"].IconSource);
        Assert.True(items["rota"].Missing);
        Assert.Null(items["rota"].IconSource);
    }

    [Fact]
    public void Missing_folders_and_broken_shortcuts_are_reported_not_thrown()
    {
        using var box = new Sandbox();
        box.File(@"Games Folder\mala.lnk", "not a shortcut");
        var result = ShelfScanner.Scan(new HubSettings
        {
            WorkFolder = box.Games,
            DocumentFolders = [new() { Name = "No", Path = box.At("nada") }],
        });
        Assert.Empty(result.Items);
        Assert.Equal(2, result.Errors.Count);
        Assert.Empty(ShelfScanner.Scan(new HubSettings()).Errors);
    }

    [Fact]
    public void Overrides_search_and_order()
    {
        var settings = new HubSettings
        {
            DocumentFolders = [new() { Name = "Hoja de vida", Path = "a" }, new() { Name = "Certificados", Path = "b" }],
        };
        var data = new HubData();
        data.ShelfOverrideFor("w2").Pinned = true;
        data.ShelfOverrideFor("w1").Title = " Árbol ";
        data.ShelfOverrideFor("gone").Hidden = true;
        var items = ShelfLibrary.Merge(
        [
            Item("cert", "Inglés", ShelfSection.Documents, "Certificados", 9),
            Item("old", "CV viejo", ShelfSection.Documents, "Hoja de vida", 1),
            Item("new", "CV nuevo", ShelfSection.Documents, "Hoja de vida", 2),
            Item("w1", "Zeta"),
            Item("w2", "Zoom"),
            Item("w3", "Brave"),
            Item("gone", "Oculto"),
        ], data);

        List<string> Ids(ShelfFilter filter) => ShelfLibrary.Query(items, filter, settings).Select(i => i.Id).ToList();

        Assert.Equal(["w2", "w1", "w3", "new", "old", "cert"], Ids(new()));
        Assert.Equal(["new", "old", "cert"], Ids(new(Section: ShelfSection.Documents)));
        Assert.Equal(["cert"], Ids(new(Group: "Certificados")));
        Assert.Equal(["new", "old"], Ids(new("hoja de vida")));
        Assert.Equal(["w1"], Ids(new("arbol")));
        Assert.Equal(["gone"], Ids(new(Hidden: true)));
    }

    [Fact]
    public void Old_hub_json_loads_and_shelf_settings_round_trip()
    {
        using var box = new Sandbox();
        box.File("hub.json", """
            {
              "Version": 1,
              "Settings": { "GamesFolder": "g", "StripEdge": "Top" },
              "Overrides": { "a": { "Favorite": true } },
              "ManualGames": [ { "Id": "m", "Title": "M", "Executable": "m.exe" } ],
              "Tracked": { "a": { "Seconds": 5 } }
            }
            """);
        var store = new HubStore(box.Root);

        var data = store.Load();
        Assert.Equal("g", data.Settings.GamesFolder);
        Assert.Equal(StripEdge.Top, data.Settings.StripEdge);
        Assert.True(data.Overrides["a"].Favorite);
        Assert.Single(data.ManualGames);
        Assert.Equal(5, data.Tracked["a"].Seconds);
        Assert.Null(data.Settings.WorkFolder);
        Assert.Empty(data.Settings.DocumentFolders);
        Assert.Empty(data.Shelf);

        data.Settings.WorkFolder = "w";
        data.Settings.DocumentFolders.Add(new() { Name = "CV", Path = "d" });
        data.ShelfOverrideFor("doc:x").Pinned = true;
        store.Save(data);
        var loaded = store.Load();
        Assert.Equal("w", loaded.Settings.WorkFolder);
        Assert.Equal("d", Assert.Single(loaded.Settings.DocumentFolders).Path);
        Assert.True(loaded.Shelf["doc:x"].Pinned);
    }

    [Fact]
    public void Launcher_refuses_without_starting_anything()
    {
        using var box = new Sandbox();
        var exe = box.File("virus.exe");
        var doc = Item("d", "d", ShelfSection.Documents) with { Path = exe };
        Assert.NotNull(ShelfLauncher.Open(doc));
        Assert.NotNull(ShelfLauncher.Open(doc with { Path = box.At("no.pdf") }));
        Assert.NotNull(ShelfLauncher.Open(Item("w", "w") with { Path = box.File("a.bat") }));
        Assert.NotNull(ShelfLauncher.Open(Item("m", "m") with { Path = box.File("m.lnk"), Missing = true }));
        Assert.NotNull(ShelfLauncher.Reveal(doc with { Path = box.At("no.pdf") }));
    }

    [Fact]
    public void Reveal_quotes_only_the_path() => Assert.Equal(
        "/select,\"C:\\Mis docs\\CV, Ana.pdf\"", ShelfLauncher.RevealArguments(@"C:\Mis docs\CV, Ana.pdf"));
}
