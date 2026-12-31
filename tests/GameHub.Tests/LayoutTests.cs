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
        Layout.Arrange(s, section.Id, items.Select(i => i.Id), items[2].Id, -5);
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
        Assert.DoesNotContain(items[0].Id, section.Order);
    }

    [Fact]
    public void Arranged_order_rules_until_it_is_cleared()
    {
        var (s, data) = (new HubSettings(), new HubData());
        Layout.Ensure(s);
        var section = Layout.AddSection(s, "Trabajo");
        HubItem Make(string name) => new() { Id = "item:" + name, Title = name, SectionId = section.Id, Path = @"C:\none\" + name };
        List<HubItem> all = [Make("a"), Make("b"), Make("c"), Make("d")];
        List<string> Ids() => ItemLibrary.InSection(ItemLibrary.Merge(all, data), section).ConvertAll(i => i.Id[5..]);
        void Move(string id, int by) => Layout.Arrange(s, section.Id, Ids().Select(x => "item:" + x), "item:" + id, by);

        Move("d", -2);
        Assert.Equal(["a", "d", "b", "c"], Ids());

        // Something new goes last, and what is away for a while comes back to its place.
        var d = all[3];
        all.Remove(d);
        all.Insert(0, Make("0"));
        Assert.Equal(["a", "b", "c", "0"], Ids());
        Move("0", -1);
        all.Add(d);
        Assert.Equal(["a", "d", "b", "0", "c"], Ids());

        Layout.Pin(s, data, Make("c"), true);
        Assert.Equal(["c", "a", "d", "b", "0"], Ids());
        Move("c", 1);
        Assert.Equal(["a", "c", "d", "b", "0"], Ids());

        section.Order.Clear();
        Assert.Equal(["c", "0", "a", "b", "d"], Ids());
        Layout.Arrange(s, section.Id, ["item:a"], "item:nada", 1);
        Layout.Arrange(s, "nada", ["item:a"], "item:a", 1);
        Assert.Empty(section.Order);
    }

    [Fact]
    public void Games_can_be_arranged_too()
    {
        var s = Settled();
        HubGame Make(string id, bool favorite = false) => new()
        {
            Id = id, Title = id, Platform = GamePlatform.Standalone, State = InstallState.Ready, Favorite = favorite,
            Launch = new LaunchSpec(LaunchKind.Executable, id), Artwork = new Artwork(),
        };
        List<HubGame> games = [Make("a"), Make("b", favorite: true), Make("c")];
        List<string> Ids() => Library.InSection(games, s.Sections[0], SortMode.Name).ConvertAll(g => g.Id);

        Assert.Equal(["b", "a", "c"], Ids());
        Layout.Arrange(s, "games", Ids(), "c", -2);
        games.Add(Make("0"));
        Assert.Equal(["c", "b", "a", "0"], Ids());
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

    [Fact]
    public void Bars_share_the_distance_most_of_them_had_unless_told_otherwise()
    {
        static HubSettings With(bool same) => new()
        {
            SameGap = same, SettledLayout = true,
            Docks = [new() { Id = "main", Gap = 15 }, new() { Id = "a", Gap = 21 }, new() { Id = "b", Gap = 21 }],
            Sections = [new() { Id = "m", Name = "m" }, new() { Id = "a", Name = "a", DockId = "a" }, new() { Id = "b", Name = "b", DockId = "b" }],
        };
        var s = With(same: true);
        Layout.Ensure(s);
        Assert.All(s.Docks, d => Assert.Equal(21, d.Gap));
        s = With(same: false);
        Layout.Ensure(s);
        Assert.Equal([15d, 21d, 21d], s.Docks.Select(d => d.Gap));
    }

    [Fact]
    public void A_colour_of_ones_own_is_strong_enough_to_be_seen()
    {
        var g = new GlassConfig();
        g.Dye("#6B2E3C");
        Assert.Equal((GlassColor.Custom, "#6B2E3C", 45d), (g.Color, g.Custom, g.Tint));
        g.Tint = 80;
        g.Dye();
        Assert.Equal(80, g.Tint);
    }

    [Fact]
    public void A_tab_can_go_to_any_bar_and_a_bar_to_any_place()
    {
        var s = new HubSettings();
        Layout.Ensure(s);
        var a = Layout.AddSection(s, "a");
        var b = Layout.AddSection(s, "b");
        var dock = Layout.Separate(s, a.Id);
        Layout.Leave(dock, DockEdge.Top, 0.3, 1.4);
        Assert.Equal((DockEdge.Top, 0.3, 1d), (dock.Edge, dock.X, dock.Y));
        Layout.Join(s, b.Id, dock.Id);
        Assert.Equal(dock.Id, b.DockId);
        Layout.Join(s, b.Id, "no existe");
        Assert.Equal(dock.Id, b.DockId);
        Layout.Settle(dock, DockEdge.Left, 2);
        Assert.Equal((DockEdge.Left, 2, null, null), (dock.Edge, dock.Align, dock.X, dock.Y));
        Layout.Join(s, a.Id);
        Layout.Join(s, b.Id);
        Assert.Single(s.Docks);
    }

    [Fact]
    public void Data_from_before_the_name_changed_stays_in_use()
    {
        using var box = new Sandbox();
        Assert.Equal(Path.Combine(box.Root, "Desklean"), HubStore.FolderIn(box.Root));
        var former = Directory.CreateDirectory(Path.Combine(box.Root, "DesktopGameHub")).FullName;
        File.WriteAllText(Path.Combine(former, "hub.json"), "{}");
        Assert.Equal(former, HubStore.FolderIn(box.Root));
    }

    [Fact]
    public void A_bar_near_a_margin_or_the_middle_is_drawn_to_it()
    {
        Assert.Equal((126.0, 0), Layout.Snap(133, 200, 0, 1000, 26, 16));
        Assert.Equal((500.0, 1), Layout.Snap(489, 200, 0, 1000, 26, 16));
        Assert.Equal((874.0, 2), Layout.Snap(5000, 200, 0, 1000, 26, 16));
        Assert.Equal((300.0, null), Layout.Snap(300, 200, 0, 1000, 26, 16));
    }

    [Theory]
    [InlineData(DockEdge.Bottom, 1, 0, DockEdge.Top, 1)]
    [InlineData(DockEdge.Bottom, 0, 1, DockEdge.Left, 1)]
    [InlineData(DockEdge.Bottom, 2, 2, DockEdge.Bottom, 2)]
    [InlineData(DockEdge.Left, 2, 2, DockEdge.Right, 2)]
    public void Dropped_on_a_recommended_place_it_is_the_same_as_choosing_it(DockEdge from, int column, int row, DockEdge edge, int align)
    {
        var dock = new DockConfig { Id = "x", Edge = from, X = 0.2, Y = 0.2 };
        Layout.Drop(dock, column, row, 0.4, 0.4, 0.6, 0.5);
        Assert.Equal((edge, align, null, null), (dock.Edge, dock.Align, dock.X, dock.Y));
    }

    [Fact]
    public void Dropped_anywhere_else_it_opens_towards_the_side_with_more_room()
    {
        var dock = new DockConfig { Id = "x" };
        Layout.Drop(dock, null, null, 0.2, 0.1, 0.4, 0.2);
        Assert.Equal((DockEdge.Top, 0.1), (dock.Edge, dock.Y));
        Assert.Equal(0.3, dock.X!.Value, 6);
        Layout.Drop(dock, 0, null, 0.02, 0.6, 0.2, 0.7);
        Assert.Equal((DockEdge.Left, 0.0), (dock.Edge, dock.X));
        Assert.Equal(0.65, dock.Y!.Value, 6);
    }

    [Fact]
    public void A_bar_takes_the_size_given_to_its_pinned_tab_and_a_board_keeps_its_own()
    {
        var s = new HubSettings();
        s.Docks.Add(new DockConfig { Id = "main", Pinned = "b" });
        s.Docks.Add(new DockConfig { Id = "c", Edge = DockEdge.Left });
        s.Sections.AddRange([
            new() { Id = "a", Name = "A", PinnedWidth = 300, PinnedHeight = 100 }, new() { Id = "b", Name = "B", PinnedWidth = 500, PinnedHeight = 200 },
            new() { Id = "n", Name = "N", Kind = SectionKind.Board, PinnedWidth = 700, PinnedHeight = 400 }, new() { Id = "c", Name = "C", DockId = "c", PinnedWidth = 90, PinnedHeight = 640 }]);
        Layout.Ensure(s);
        Assert.Equal((500.0, 200.0), (s.Docks[0].Long, s.Docks[0].Deep));
        // Against a side of the screen the long way is down.
        Assert.Equal((640.0, 90.0), (s.Docks[1].Long, s.Docks[1].Deep));
        Assert.Equal((null, null, 700.0), (s.Sections[0].PinnedWidth, s.Sections[1].PinnedWidth, s.Sections[2].PinnedWidth));
        // What was chosen since then is not touched.
        Layout.Resize(s.Docks[0], 250, 80);
        Layout.Ensure(s);
        Assert.Equal(250, s.Docks[0].Long);
    }
}
