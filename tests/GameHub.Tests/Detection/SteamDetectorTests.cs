using GameHub.Core;
using GameHub.Core.Detection;

namespace GameHub.Tests.Detection;

public sealed class SteamDetectorTests : IDisposable
{
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    private void Manifest(string library, string appId, string name, int flags) =>
        _box.File($@"{library}\steamapps\appmanifest_{appId}.acf",
            $"\"AppState\"\n{{\n\"appid\" \"{appId}\"\n\"name\" \"{name}\"\n\"StateFlags\" \"{flags}\"\n\"installdir\" \"{name}\"\n}}");

    private void Account(string account, int minutes, long lastPlayed, DateTime modified)
    {
        var file = _box.File($@"Steam\userdata\{account}\config\localconfig.vdf",
            "\"UserLocalConfigStore\" { \"Software\" { \"Valve\" { \"Steam\" { \"Apps\" { \"10\" { "
            + $"\"Playtime\" \"{minutes}\" \"LastPlayed\" \"{lastPlayed}\" }} }} }} }} }} }}");
        File.SetLastWriteTimeUtc(file, modified);
    }

    private Dictionary<string, DetectedGame> Detect(DetectionPaths? paths = null) =>
        new SteamDetector().Detect(paths ?? _box.Paths).ToDictionary(g => g.Id);

    [Fact]
    public void ReadsStatesAcrossLibrariesAndIgnoresMissingOnes()
    {
        var second = _box.Folder("Second");
        var missing = _box.At("Gone");
        _box.File(@"Steam\steamapps\libraryfolders.vdf",
            "\"libraryfolders\" { "
            + $"\"0\" {{ \"path\" \"{second.Replace(@"\", @"\\")}\" }} \"1\" {{ \"path\" \"{missing.Replace(@"\", @"\\")}\" }} }}");
        Manifest("Steam", "10", "Ten", 4);
        Manifest("Second", "20", "Twenty", 6);
        Manifest("Steam", "228980", "Redist", 4);
        Manifest("Steam", "431960", "Wallpaper Engine", 4);

        var games = Detect();

        Assert.Equal(["steam:10", "steam:20", "steam:431960"], games.Keys.Order());
        Assert.Equal(InstallState.Ready, games["steam:10"].State);
        Assert.Equal(InstallState.UpdatePending, games["steam:20"].State);
        Assert.Equal(Path.Combine(second, "steamapps", "common", "Twenty"), games["steam:20"].InstallDir);
        Assert.Equal("steam://rungameid/10", games["steam:10"].Launch.Target);
        Assert.True(games["steam:431960"].IsUtility);
    }

    [Fact]
    public void FindsArtworkInHashSubfolders()
    {
        Manifest("Steam", "10", "Ten", 4);
        var cover = _box.File(@"Steam\appcache\librarycache\10\abc123\library_capsule.jpg");
        var hero = _box.File(@"Steam\appcache\librarycache\10\def456\library_hero.jpg");
        var blur = _box.File(@"Steam\appcache\librarycache\10\library_hero_blur.jpg");
        var logo = _box.File(@"Steam\appcache\librarycache\10\logo.png");

        var art = Detect()["steam:10"].Artwork;

        Assert.Equal((cover, hero, blur, logo), (art.Cover, art.Hero, art.HeroBlur, art.Logo));
    }

    [Fact]
    public void UrlShortcutOfUninstalledGameIsReportedAndInstalledOneKeepsManifestName()
    {
        Manifest("Steam", "10", "Transformice", 4);
        _box.Url("rr", "steam://rungameid/10");
        _box.Url("Overwatch®", "steam://rungameid/99");
        var cover = _box.File(@"Steam\appcache\librarycache\99\library_600x900.jpg");

        var games = Detect();

        Assert.Equal(2, games.Count);
        Assert.Equal("Transformice", games["steam:10"].Title);
        var missing = games["steam:99"];
        Assert.Equal(("Overwatch®", InstallState.NotInstalled), (missing.Title, missing.State));
        Assert.Equal("steam://rungameid/99", missing.Launch.Target);
        Assert.Equal(cover, missing.Artwork.Cover);
    }

    [Fact]
    public void UsesMostRecentAccountUnlessOneIsChosen()
    {
        Manifest("Steam", "10", "Ten", 4);
        Account("111", 50, 1_700_000_000, DateTime.UtcNow.AddDays(-5));
        Account("222", 7, 0, DateTime.UtcNow);

        var recent = Detect()["steam:10"];
        Assert.Equal(7, recent.PlatformMinutes);
        Assert.Null(recent.PlatformLastPlayed);

        var chosen = Detect(_box.Paths with { SteamAccount = "111" })["steam:10"];
        Assert.Equal(50, chosen.PlatformMinutes);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), chosen.PlatformLastPlayed);
    }
}
