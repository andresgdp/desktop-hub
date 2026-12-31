namespace GameHub.Core.Detection;

/// <summary>A Steam profile used on this PC. Id is its userdata folder name.</summary>
public sealed record SteamAccount(string Id, string Name);

public static class SteamAccounts
{
    private const long IndividualBase = 76561197960265728;

    public static IReadOnlyList<SteamAccount> List() =>
        LibraryScanner.DefaultPaths("").SteamRoot is { } root ? List(root) : [];

    public static IReadOnlyList<SteamAccount> List(string steamRoot)
    {
        try
        {
            var file = Path.Combine(steamRoot, "config", "loginusers.vdf");
            if (!File.Exists(file)) return [];
            return (Vdf.Parse(File.ReadAllText(file)).Find("users")?.Children ?? new Dictionary<string, VdfNode>())
                .Where(u => long.TryParse(u.Key, out var id) && id > IndividualBase)
                .Select(u => new SteamAccount((long.Parse(u.Key) - IndividualBase).ToString(), u.Value.GetString("PersonaName") ?? L.T("Cuenta sin nombre")))
                .Where(a => File.Exists(Path.Combine(steamRoot, "userdata", a.Id, "config", "localconfig.vdf")))
                .OrderBy(a => a.Name).ToList();
        }
        catch (IOException) { return []; }
    }
}
