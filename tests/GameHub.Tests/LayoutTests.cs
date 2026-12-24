using GameHub.Core;
using GameHub.Tests.Detection;

namespace GameHub.Tests;

public class LayoutTests
{
    private static HubSettings Settled()
    {
        var s = new HubSettings();
        Layout.Ensure(s);
        return s;
    }

    [Fact]
    public void Old_hub_json_loads_without_losing_anything()
    {
        using var box = new Sandbox();
        box.File("hub.json", """
            {
              "Version": 1,
              "Settings": {
                "GamesFolder": "g", "StripEdge": "Top", "StripHeight": 200, "StripVisible": false,
                "WorkFolder": "w", "DocumentFolders": [ { "Name": "CV", "Path": "d" } ]
              },
              "Overrides": { "a": { "Favorite": true } },
              "ManualGames": [ { "Id": "m", "Title": "M", "Executable": "m.exe" } ],
              "Tracked": { "a": { "Seconds": 5 } },
              "Shelf": { "doc:x": { "Pinned": true } }
            }
            """);

        var data = new HubStore(box.Root).Load();

        Assert.Equal("g", data.Settings.GamesFolder);
        Assert.Equal(StripEdge.Top, data.Settings.StripEdge);
        Assert.True(data.Overrides["a"].Favorite);
        Assert.Single(data.ManualGames);
        Assert.Equal(5, data.Tracked["a"].Seconds);
        Assert.Empty(data.Items);
        Assert.Empty(data.Settings.Sections);
        Assert.False(data.Settings.SettledLayout);
        Assert.Equal("claro", data.Settings.Glass.Style);
        Assert.Empty(Directory.GetFiles(box.Root, "hub.damaged-*"));
    }

    [Fact]
    public void New_settings_round_trip_without_duplicating_defaults()
    {
        using var box = new Sandbox();
        var store = new HubStore(box.Root);
        var data = new HubData();
        var s = data.Settings;
        Layout.Ensure(s);
        s.Docks[0].Widgets = [WidgetKind.Clock, WidgetKind.Moon];
        Layout.Separate(s, "games");
        s.Glass.Apply("humo");
        s.Clock.Style = ClockStyle.Words;
        s.Weather.City = new CityPlace { Name = "Cali", Latitude = 3.45, Longitude = -76.53 };
        s.OpenOnClick = true;
        data.ItemFor("item:x").Pinned = true;
        store.Save(data);

        var loaded = store.Load();
        var l = loaded.Settings;
        Assert.Equal([WidgetKind.Clock, WidgetKind.Moon], l.Docks[0].Widgets);
        Assert.Empty(l.Docks[1].Widgets);
        Assert.Equal(("humo", 8d, 50d, 25d), (l.Glass.Style, l.Glass.Blur, l.Glass.Tint, l.Glass.Prism));
        Assert.Equal((ClockStyle.Words, "Cali", true, true), (l.Clock.Style, l.Weather.City!.Name, l.OpenOnClick, l.SettledLayout));
        Assert.Equal("games", Assert.Single(l.Sections).DockId);
        Assert.True(loaded.Items["item:x"].Pinned);
    }

    [Fact]
    public void Glass_presets_keep_shape_and_ignore_unknown_names()
    {
        var glass = new GlassConfig { Round = 40 };
        glass.Apply("solido");
        glass.Apply("nada");
        Assert.Equal(("solido", 40d, 0d, 96d, 25d, 40d), (glass.Style, glass.Blur, glass.Refraction, glass.Tint, glass.Rim, glass.Round));
    }

    [Fact]
    public void Ensure_creates_once_and_is_idempotent()
    {
        var s = Settled();
        Layout.Ensure(s);
        var games = Assert.Single(s.Sections);
        Assert.Equal(("games", "Juegos", SectionKind.Games), (games.Id, games.Name, games.Kind));
        Assert.Equal("main", Assert.Single(s.Docks).Id);

        var mine = Layout.AddSection(s, " Trabajo ");
        Layout.RemoveSection(s, "games");
        Layout.Ensure(s);
        Assert.Equal("Trabajo", Assert.Single(s.Sections).Name);
        Assert.Equal(32, mine.Id.Length);
    }

    [Fact]
    public void Ensure_repairs_docks_and_visibility()
    {
        var s = Settled();
        s.Docks.Clear();
        s.Docks.Add(new DockConfig { Id = "vacío" });
        s.Sections[0].DockId = "nada";
        s.Sections[0].Visible = false;
        Layout.Ensure(s);
        Assert.Equal("main", Assert.Single(s.Docks).Id);
        Assert.Equal(("main", true), (s.Sections[0].DockId, s.Sections[0].Visible));
    }

    [Fact]
    public void Last_section_stays_and_sections_move_within_bounds()
    {
        var s = Settled();
        Layout.RemoveSection(s, "games");
        Assert.Single(s.Sections);

        var a = Layout.AddSection(s, "a", "nada");
        var b = Layout.AddSection(s, "", "main");
        Assert.Equal(("main", "Nueva sección"), (a.DockId, b.Name));
        Layout.MoveSection(s, b.Id, -99);
        Layout.MoveSection(s, "games", int.MaxValue);
        Layout.MoveSection(s, "nada", 1);
        Assert.Equal([b.Id, a.Id, "games"], s.Sections.Select(x => x.Id));
        Layout.RemoveSection(s, "nada");
        Assert.Equal(3, s.Sections.Count);
    }

    [Fact]
    public void Separate_takes_free_spots_and_join_cleans_up()
    {
        var s = Settled();
        (s.Docks[0].Size, s.Docks[0].Gap, s.Docks[0].Shape) = (80, 10, DockShape.Drop);
        var ids = Enumerable.Range(0, 5).Select(i => Layout.AddSection(s, $"s{i}").Id).ToList();

        var docks = ids.Select(id => Layout.Separate(s, id)).ToList();

        Assert.Equal(
            [(DockEdge.Left, 1), (DockEdge.Right, 1), (DockEdge.Top, 1), (DockEdge.Bottom, 0), (DockEdge.Bottom, 2)],
            docks.Select(d => (d.Edge, d.Align)));
        Assert.Equal((ids[0], 80d, 10d, DockShape.Drop), (docks[0].Id, docks[0].Size, docks[0].Gap, docks[0].Shape));
        Assert.Empty(docks[0].Widgets);
        Assert.Same(docks[0], Layout.Separate(s, ids[0]));

        Layout.Join(s, ids[0]);
        Assert.Equal("main", s.Sections.Single(x => x.Id == ids[0]).DockId);
        Assert.DoesNotContain(docks[0], s.Docks);
        Assert.Equal(DockEdge.Left, Layout.Separate(s, ids[0]).Edge);
        Layout.RemoveSection(s, ids[1]);
        Assert.DoesNotContain(docks[1], s.Docks);
        Assert.Throws<ArgumentException>(() => Layout.Separate(s, "nada"));
    }

    [Fact]
    public void Adding_removing_and_moving_items_never_touches_files()
    {
        using var box = new Sandbox();
        var docs = box.Folder("Docs");
        var inside = box.File(@"Docs\a.pdf");
        var outside = box.File(@"Otros\b.pdf");
        var other = box.File(@"Otros\c.pdf");
        var data = new HubData();
        var s = data.Settings;
        Layout.Ensure(s);
        var section = Layout.AddSection(s, "Docs");
        section.Folders.Add(docs);
        List<HubItem> Visible() => ItemLibrary.InSection(ItemLibrary.Merge(SectionScanner.Scan(s.Sections).Items, data), section);

        Assert.Equal(3, Layout.AddPaths(s, data, section.Id, [inside, outside, other, outside.ToUpperInvariant(), "relativo", ""]));
        Assert.Equal(0, Layout.AddPaths(s, data, "games", [inside]));
        Assert.Equal(0, Layout.AddPaths(s, data, "nada", [inside]));

        var items = Visible();
        Layout.MoveItem(s, items[2], -5);
        Assert.Equal(["c", "a", "b"], Visible().Select(i => i.Title));

        foreach (var item in Visible()) Layout.RemoveItem(s, item);
        Assert.Empty(Visible());
        Assert.Empty(section.Items);
        Assert.Equal([inside], section.Removed);
        Assert.True(File.Exists(inside) && File.Exists(outside));

        Assert.Equal(1, Layout.AddPaths(s, data, section.Id, [inside]));
        Assert.Equal("a", Assert.Single(Visible()).Title);

        // One that only comes from the folder is just hidden.
        section.Items.Clear();
        Layout.RemoveItem(s, Assert.Single(Visible()));
        Assert.Empty(Visible());
        Layout.MoveItem(s, items[0], 1);
    }

    [Fact]
    public void Sending_an_item_takes_it_out_of_one_section_only()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var file = Path.Combine(root, "a.txt");
            File.WriteAllText(file, "");
            var (s, data) = (new HubSettings(), new HubData());
            Layout.Ensure(s);
            HubSection from = Layout.AddSection(s, "Trabajo"), to = Layout.AddSection(s, "Documentos");
            from.Folders.Add(root);
            List<HubItem> In(HubSection x) => ItemLibrary.InSection(ItemLibrary.Merge(SectionScanner.Scan(s.Sections).Items, data), x);

            Assert.True(Layout.SendItem(s, data, Assert.Single(In(from)), to.Id));
            Assert.Empty(In(from));
            var moved = Assert.Single(In(to));
            Assert.False(Layout.SendItem(s, data, moved, "games"));
            Assert.False(Layout.SendItem(s, data, moved, to.Id));

            // Back where it was: its folder lists it again, not a copy added by hand.
            Assert.True(Layout.SendItem(s, data, moved, from.Id));
            Assert.Empty(In(to));
            Assert.False(Assert.Single(In(from)).AddedByHand);
            Assert.Empty(from.Removed);
            Assert.True(File.Exists(file));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
