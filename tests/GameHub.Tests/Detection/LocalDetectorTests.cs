using GameHub.Core;
using GameHub.Core.Detection;

namespace GameHub.Tests.Detection;

public sealed class LocalDetectorTests : IDisposable
{
    private readonly Sandbox _box = new();

    public void Dispose() => _box.Dispose();

    [Fact]
    public void RiotEmitsProductShortcutsOnly()
    {
        var client = _box.File(@"Riot\RiotClientServices.exe");
        _box.Folder(@"Metadata\valorant.live");
        _box.Folder(@"Metadata\league_of_legends.live");
        _box.Lnk("VALORANT", client, "--launch-product=valorant --launch-patchline=live");
        _box.Lnk("League of Legends", client, "--launch-product=league_of_legends --launch-patchline=live");
        _box.Lnk("Riot Client", client);

        var games = new RiotDetector().Detect(_box.Paths).ToDictionary(g => g.Id);

        Assert.Equal(["riot:league_of_legends", "riot:valorant"], games.Keys.Order());
        Assert.Equal(["LeagueClientUx", "League of Legends"], games["riot:league_of_legends"].ProcessNames);
        var valorant = games["riot:valorant"];
        Assert.Equal((LaunchKind.Executable, client), (valorant.Launch.Kind, valorant.Launch.Target));
        Assert.Contains("--launch-product=valorant", valorant.Launch.Arguments);
        Assert.Equal(InstallState.Ready, valorant.State);
        Assert.Null(valorant.InstallDir);

        var utility = Assert.Single(new FolderDetector().Detect(_box.Paths));
        Assert.Equal("Riot Client", utility.Title);
        Assert.True(utility.IsUtility);
    }

    [Fact]
    public void Ps2CleansTitlesFindsCoversAndBreaksWithoutEmulator()
    {
        var emulator = _box.File(@"pcsx2\pcsx2-qt.exe");
        var iso = _box.File(@"ps2\sub\FIFA_Street 2 (Europe) [v1].iso");
        _box.File(@"ps2\notes.txt");
        var cover = _box.File(@"pcsx2\Caratulas\FIFA Street 2.jpg");
        var paths = _box.Paths with { Pcsx2Exe = emulator, Ps2Folders = [_box.At("ps2")] };

        var game = Assert.Single(new Ps2Detector().Detect(paths));

        Assert.Equal("ps2:fifa_street 2 (europe) [v1]", game.Id);
        Assert.Equal("FIFA Street 2", game.Title);
        Assert.Equal($"-batch -fullscreen -- \"{iso}\"", game.Launch.Arguments);
        Assert.Equal(cover, game.Artwork.Cover);
        Assert.Equal(["pcsx2-qt"], game.ProcessNames);
        Assert.Equal(InstallState.Ready, game.State);

        var broken = Assert.Single(new Ps2Detector().Detect(paths with { Pcsx2Exe = null }));
        Assert.Equal(InstallState.Broken, broken.State);
    }

    [Fact]
    public void FolderHandlesUtilitiesBrokenTargetsAndUnicodeFromMtaThread()
    {
        var exe = _box.File(@"Library\Jedi\Game\Binaries\Win64\jedi.exe");
        _box.Lnk("STAR WARS Jedi - Survivor", exe);
        File.Move(Path.Combine(_box.Games, "STAR WARS Jedi - Survivor.lnk"), Path.Combine(_box.Games, "Jedi® Survivor™.lnk"));
        _box.Lnk("eden", _box.At(@"Downloads\eden.exe"));
        _box.Lnk("PCSX2", _box.File(@"pcsx2\pcsx2-qt.exe"));
        _box.Lnk("Minecraft Launcher", _box.File(@"mc\MinecraftLauncher.exe"));
        _box.File(@"Games Folder\Q.exe");

        IReadOnlyList<DetectedGame> found = [];
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { found = new FolderDetector().Detect(_box.Paths); }
            catch (Exception e) { failure = e; }
        });
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
        var games = found.ToDictionary(g => g.Title);

        var jedi = games["Jedi® Survivor™"];
        Assert.Equal(_box.At(@"Library\Jedi"), jedi.InstallDir);
        Assert.Equal("exe:" + exe.ToLowerInvariant(), jedi.Id);
        Assert.False(jedi.IsUtility);
        Assert.Equal((InstallState.Broken, true), (games["eden"].State, games["eden"].IsUtility));
        Assert.True(games["PCSX2"].IsUtility);
        Assert.False(games["Minecraft"].IsUtility);
        Assert.Null(games["Minecraft"].InstallDir);
        Assert.Contains("javaw", games["Minecraft"].ProcessNames);
        Assert.Null(games["Q"].InstallDir);
        Assert.Equal(["Q"], games["Q"].ProcessNames);
    }

    [Theory]
    [InlineData(@"C:\tool.exe")]
    [InlineData(@"D:\Games\tool.exe")]
    [InlineData(@"D:\Games\Game\tool.exe")]
    [InlineData(@"D:\Archivo de programas\tool.exe")]
    [InlineData(@"C:\Program Files\tool.exe")]
    public void FolderNeverUsesSharedFoldersAsInstallDir(string target)
    {
        _box.Lnk("Thing", target);
        var game = Assert.Single(new FolderDetector().Detect(_box.Paths));
        Assert.Null(game.InstallDir);
        Assert.Equal(["tool"], game.ProcessNames);
    }

    [Theory]
    [InlineData(Environment.SpecialFolder.UserProfile)]
    [InlineData(Environment.SpecialFolder.DesktopDirectory)]
    public void FolderRejectsProfileAndDesktop(Environment.SpecialFolder folder)
    {
        _box.Lnk("Thing", Path.Combine(Environment.GetFolderPath(folder), "tool.exe"));
        Assert.Null(Assert.Single(new FolderDetector().Detect(_box.Paths)).InstallDir);
    }

    [Fact]
    public void ScannerIsolatesFailuresAndRemovesDuplicates()
    {
        _box.File(@"Games Folder\A.exe");
        var scanner = new LibraryScanner([new Failing(), new FolderDetector(), new FolderDetector()]);

        var result = scanner.Scan(_box.Paths);

        Assert.Single(result.Games);
        Assert.Equal("Failing: boom", Assert.Single(result.Errors));
    }

    private sealed class Failing : IGameDetector
    {
        public string Name => "Failing";

        public IReadOnlyList<DetectedGame> Detect(DetectionPaths paths) => throw new InvalidOperationException("boom");
    }
}
