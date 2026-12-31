namespace GameHub.Core;

/// <summary>What the user chose in the first-run guide.</summary>
public sealed class WelcomePlan
{
    public List<string> Programs { get; } = [];
    /// <summary>Each one becomes a tab that shows what the folder holds.</summary>
    public List<(string Path, string Name)> Folders { get; } = [];
    /// <summary>Tabs that are suggested to whoever has none yet. Without a folder they start empty.</summary>
    public List<(string Name, string? Folder, ItemSort Sort, string Icon)> Starters { get; } = [];
    public bool Board { get; set; }
    public bool Tasks { get; set; }

    /// <summary>Adds what was chosen to the bars. What is already there is left alone, so the guide can be repeated.</summary>
    public void Apply(HubSettings s, HubData data)
    {
        if (Programs.Count > 0)
        {
            var section = s.Sections.FirstOrDefault(IsPrograms) ?? Layout.AddSection(s, L.T("Programas"));
            Layout.AddPaths(s, data, section.Id, Programs);
        }
        foreach (var (folder, name) in Folders)
            if (!Shows(s, folder)) { var section = Layout.AddSection(s, name); section.Folders.Add(folder); section.ShowFolders = true; }
        foreach (var (name, folder, sort, icon) in Starters)
        {
            if (folder is null ? s.Sections.Any(x => x.Name == name) : Shows(s, folder)) continue;
            var section = Layout.AddSection(s, name);
            (section.Sort, section.Icon, section.ShowFolders) = (sort, icon, folder is not null);
            if (folder is not null) section.Folders.Add(folder);
        }
        if (Board && !Has(s, SectionKind.Board)) Layout.AddSection(s, L.T("Tablero"), kind: SectionKind.Board);
        if (Tasks && !Has(s, SectionKind.Tasks)) Layout.AddSection(s, L.T("Tareas"), kind: SectionKind.Tasks);
    }

    public static bool Has(HubSettings s, SectionKind kind) => s.Sections.Any(x => x.Kind == kind);

    public static bool Shows(HubSettings s, string folder) => s.Sections.Any(x => x.Folders.Any(f =>
        string.Equals(Path.TrimEndingDirectorySeparator(f), Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase)));

    private static bool IsPrograms(HubSection x) => x.Kind == SectionKind.Items && x.Folders.Count == 0 && L.Everywhere(L.T("Programas")).Any(p => Library.Fold(p) == Library.Fold(x.Name));
}
