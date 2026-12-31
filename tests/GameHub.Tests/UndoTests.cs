using GameHub.Core;

namespace GameHub.Tests;

/// <summary>What was taken away can come back, and nothing the user chose depends on a file that may leave.</summary>
public sealed class UndoTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("desklean-undo").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    private string File_(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return path;
    }

    private static HubItem Item(HubSection section, string path) => SectionScanner.Scan([section]).Items.First(i => i.Path == path);

    [Fact]
    public void What_was_added_by_hand_comes_back_one_by_one()
    {
        var (s, data) = (new HubSettings(), new HubData());
        Layout.Ensure(s);
        var section = Layout.AddSection(s, "Cosas");
        string a = File_("a.exe"), b = File_("b.exe");
        Layout.AddPaths(s, data, section.Id, [a, b]);
        Layout.RemoveItem(s, Item(section, a));
        Layout.RemoveItem(s, Item(section, b));
        Assert.Equal([b, a], Layout.Gone(section));
        Layout.Recover(s, data, section.Id, a);
        Assert.Equal([a], section.Items);
        Assert.Equal([b], Layout.Gone(section));
    }

    [Fact]
    public void What_a_folder_lists_comes_back_without_being_added_by_hand()
    {
        var (s, data) = (new HubSettings(), new HubData());
        Layout.Ensure(s);
        var section = Layout.AddSection(s, "Carpeta");
        var a = File_(@"folder\a.pdf");
        File_(@"folder\b.pdf");
        section.Folders.Add(Path.Combine(_root, "folder"));
        Layout.RemoveItem(s, Item(section, a));
        Assert.Single(SectionScanner.Scan([section]).Items);
        Layout.Recover(s, data, section.Id, a);
        Assert.Empty(section.Items);
        Assert.Empty(Layout.Gone(section));
        Assert.Equal(2, SectionScanner.Scan([section]).Items.Count);
    }

    [Fact]
    public void Moving_to_another_tab_does_not_count_as_removing()
    {
        var (s, data) = (new HubSettings(), new HubData());
        Layout.Ensure(s);
        HubSection from = Layout.AddSection(s, "Uno"), to = Layout.AddSection(s, "Dos");
        var a = File_("a.exe");
        Layout.AddPaths(s, data, from.Id, [a]);
        Layout.SendItem(s, data, Item(from, a), to.Id);
        Assert.Empty(Layout.Gone(from));
        Assert.Equal([a], to.Items);
    }

    [Fact]
    public void Own_pictures_are_copied_once()
    {
        var data = new HubData();
        var folder = Path.Combine(_root, "data");
        var cover = File_("cover.png");
        data.OverrideFor("g").Cover = cover;
        data.OverrideFor("lost").Cover = Path.Combine(_root, "none.png");
        Assert.True(OwnImages.KeepAll(folder, data));
        var kept = data.OverrideFor("g").Cover!;
        Assert.StartsWith(folder, kept);
        File.Delete(cover);
        Assert.True(File.Exists(kept));
        Assert.Equal(Path.Combine(_root, "none.png"), data.OverrideFor("lost").Cover);
        Assert.False(OwnImages.KeepAll(folder, data));
    }

    [Fact]
    public void Glass_knows_whether_it_was_changed_by_hand()
    {
        var glass = new GlassConfig();
        glass.Apply("humo");
        Assert.True(glass.Untouched);
        var before = glass.Copy();
        glass.Blur++;
        Assert.False(glass.Untouched);
        Assert.True(before.Untouched);
    }

    [Fact]
    public void Search_finds_notes_and_pending_tasks_but_never_a_key()
    {
        var notes = new NotesData();
        notes.BoardFor("b").Cards.AddRange([new BoardCard { Id = "1", Text = "Llamar al médico" }, new BoardCard { Id = "2", Kind = CardKind.Key, Title = "Correo", Text = "secreto", Locked = "secreto" }]);
        DayTasks.Add(notes.TasksFor("t"), "Pedir cita médico", new DateOnly(2026, 1, 1));
        DayTasks.Tick(DayTasks.Add(notes.TasksFor("t"), "Médico ya visto", new DateOnly(2026, 1, 1))!, true, new DateOnly(2026, 1, 1));
        Assert.Equal(["Llamar al médico", "Pedir cita médico"], notes.Find(["b", "t"], "MEDICO").Select(x => x.Text));
        Assert.Equal("Correo", Assert.Single(notes.Find(["b"], "correo")).Text);
        Assert.Empty(notes.Find(["b"], "secreto"));
        Assert.Empty(notes.Find(["t"], "correo"));
    }

    [Fact]
    public void A_tab_taken_out_stays_on_the_monitor_of_its_bar()
    {
        var s = new HubSettings();
        Layout.Ensure(s);
        var section = Layout.AddSection(s, "Cosas");
        s.Docks[0].Screen = "other";
        Assert.Equal("other", Layout.Separate(s, section.Id).Screen);
    }
}
