using GameHub.Core;
using GameHub.Core.Detection;
using GameHub.Tests.Detection;

namespace GameHub.Tests;

public class WelcomeTests
{
    [Fact]
    public void The_guide_is_pending_only_without_saved_data()
    {
        using var box = new Sandbox();
        var store = new HubStore(box.Root);
        var data = store.Load();
        Assert.True(data.Settings.WelcomePending);
        store.Save(data);
        // Closing the PC halfway does not lose the guide.
        Assert.True(store.Load().Settings.WelcomePending);
        box.File("hub.json", """{ "Version": 1, "Settings": { "SettledLayout": true } }""");
        Assert.False(store.Load().Settings.WelcomePending);
    }

    [Fact]
    public void Choices_become_tabs_and_repeating_the_guide_adds_nothing_twice()
    {
        using var box = new Sandbox();
        var data = new HubData();
        var s = data.Settings;
        Layout.Ensure(s);
        var plan = new WelcomePlan { Board = true, Tasks = true };
        plan.Programs.Add(box.File("a.lnk"));
        plan.Folders.Add((box.Folder("Bills"), "Facturas"));

        plan.Apply(s, data);
        plan.Apply(s, data);

        Assert.Equal(["Juegos", "Programas", "Facturas", "Tablero", "Tareas"], s.Sections.Select(x => x.Name));
        Assert.Equal([SectionKind.Games, SectionKind.Items, SectionKind.Items, SectionKind.Board, SectionKind.Tasks], s.Sections.Select(x => x.Kind));
        Assert.Single(s.Sections[1].Items);
        Assert.Equal([box.At("Bills")], s.Sections[2].Folders);
    }

    [Fact]
    public void Suggested_tabs_are_added_once_and_not_beside_the_folder_they_show()
    {
        using var box = new Sandbox();
        var data = new HubData();
        Layout.Ensure(data.Settings);
        var plan = new WelcomePlan();
        plan.Folders.Add((box.Folder("Down"), "Descargas"));
        plan.Starters.Add(("Recientes", box.At("Down"), ItemSort.Newest, "rayo"));
        plan.Starters.Add(("Proyecto", null, ItemSort.Auto, "maletin"));
        plan.Apply(data.Settings, data);
        plan.Apply(data.Settings, data);
        Assert.Equal(["Juegos", "Descargas", "Proyecto"], data.Settings.Sections.Select(x => x.Name));
        Assert.Equal("maletin", data.Settings.Sections[2].Icon);
    }

    [Fact]
    public void An_empty_plan_changes_nothing()
    {
        var data = new HubData();
        Layout.Ensure(data.Settings);
        new WelcomePlan().Apply(data.Settings, data);
        Assert.Single(data.Settings.Sections);
    }

    [Fact]
    public void Programs_come_from_shortcuts_without_noise_or_repeats()
    {
        using var box = new Sandbox();
        var exe = box.File("app.exe");
        box.Lnk("Editor", exe);
        box.Lnk("Uninstall Editor", exe);
        box.Lnk("Roto", box.At("nada.exe"));
        box.Lnk("Notas", box.File("notas.txt"));
        box.Folder(@"Menu\Grupo");
        File.Copy(Path.Combine(box.Games, "Editor.lnk"), box.At(@"Menu\Grupo\editor.lnk"));
        File.Copy(Path.Combine(box.Games, "Editor.lnk"), box.At(@"Menu\Grupo\Calculadora.lnk"));

        var found = ProgramFinder.Find([box.Games, box.At("no existe")], [box.At("Menu")]);

        Assert.Equal([("Editor", true), ("Calculadora", false)], found.Select(p => (p.Title, p.Used)));
    }
}
