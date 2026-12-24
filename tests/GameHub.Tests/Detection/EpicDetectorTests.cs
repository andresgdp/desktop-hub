using System.Text.Json;
using GameHub.Core;
using GameHub.Core.Detection;

namespace GameHub.Tests.Detection;

public sealed class EpicDetectorTests : IDisposable
{
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    private void Manifest(string appName, string executable, string mainGame = "", bool incomplete = false) =>
        _box.File($@"Manifests\{appName}.item", JsonSerializer.Serialize(new
        {
            AppName = appName,
            DisplayName = appName,
            LaunchExecutable = executable,
            MainGameAppName = mainGame,
            bIsIncompleteInstall = incomplete,
            InstallLocation = _box.Folder("Epic"),
            CatalogNamespace = "fn",
            CatalogItemId = "item",
        }));

    [Fact]
    public void SkipsDlcAndIncompleteAndDeduplicatesShortcut()
    {
        Manifest("Fortnite", "Game.exe");
        Manifest("addon", "", "Fortnite");
        Manifest("addon2", "x.exe", "Fortnite");
        Manifest("Partial", "x.exe", incomplete: true);
        var icon = _box.File(@"Epic\Launcher.exe");
        _box.Url("Fortnite", "com.epicgames.launcher://apps/fn%3Aitem%3AFortnite?action=launch&silent=true", icon);
        _box.File(@"Manifests\broken.item", "{ not json");

        var game = Assert.Single(new EpicDetector().Detect(_box.Paths));

        Assert.Equal("epic:Fortnite", game.Id);
        Assert.Equal("com.epicgames.launcher://apps/fn%3Aitem%3AFortnite?action=launch&silent=true", game.Launch.Target);
        Assert.Equal(icon, game.Artwork.IconSource);
        Assert.Equal(InstallState.Ready, game.State);
    }

    [Fact]
    public void ShortcutWithoutManifestDependsOnItsIcon()
    {
        var exe = _box.File(@"Library\rocketleague\Binaries\Win64\RocketLeague.exe");
        const string url = "com.epicgames.launcher://apps/Sugar?action=launch&silent=true";
        _box.Url("Rocket League®", url, exe);
        _box.Url("Gone", "com.epicgames.launcher://apps/Gone?action=launch", _box.At("nope.exe"));

        var games = new EpicDetector().Detect(_box.Paths).ToDictionary(g => g.Id);

        var rocket = games["epic:Sugar"];
        Assert.Equal((InstallState.Ready, url), (rocket.State, rocket.Launch.Target));
        Assert.Equal(_box.At(@"Library\rocketleague"), rocket.InstallDir);
        Assert.Equal(InstallState.NotInstalled, games["epic:Gone"].State);
        Assert.Null(games["epic:Gone"].InstallDir);
    }
}
