using GameHub.Core;

namespace GameHub.Tests;

public class LibraryTests
{
    private static DetectedGame Game(string id, string title = "Juego", GamePlatform platform = GamePlatform.Standalone) => new()
    {
        Id = id, Title = title, Platform = platform,
        Launch = new LaunchSpec(LaunchKind.Executable, @"C:\none\game.exe"),
    };

    [Fact]
    public void Search_ignores_accents_case_and_punctuation()
    {
        var games = Library.Merge([Game("a", "R.E.P.O."), Game("b", "Pokémon")], new HubData());
        Assert.Equal("a", Assert.Single(Library.Query(games, new("repo"), SortMode.Name)).Id);
        Assert.Equal("b", Assert.Single(Library.Query(games, new("POKEMON"), SortMode.Name)).Id);
    }

    [Fact]
    public void Platform_minutes_are_not_added_to_tracked_time()
    {
        var data = new HubData();
        data.Tracked["s"] = new TrackedTime { Seconds = 6000 };
        data.Tracked["x"] = new TrackedTime { Seconds = 6000 };
        var games = Library.Merge([Game("s") with { PlatformMinutes = 50 }, Game("x")], data);
        Assert.Equal(50, games[0].Minutes);
        Assert.Equal(100, games[1].Minutes);
    }

    [Fact]
    public void Overrides_win_and_missing_images_fall_back()
    {
        var data = new HubData();
        data.Overrides["a"] = new GameOverride { Title = "Nuevo", IsUtility = false, Cover = @"C:\no\existe.jpg" };
        var g = Library.Merge([Game("a") with { IsUtility = true, Artwork = new Artwork(Cover: "orig") }], data)[0];
        Assert.Equal("Nuevo", g.Title);
        Assert.False(g.IsUtility);
        Assert.Equal("orig", g.Artwork.Cover);
    }

    [Fact]
    public void Clock_counts_continuous_play_but_not_sleep()
    {
        var data = new HubData();
        var clock = new SessionClock(TimeSpan.FromSeconds(30));
        var t = DateTimeOffset.UnixEpoch;
        clock.Tick(t, ["a"], data);
        clock.Tick(t.AddSeconds(10), ["a"], data);
        clock.Tick(t.AddHours(8), ["a"], data);
        Assert.True(clock.Tick(t.AddHours(8).AddSeconds(10), [], data));
        Assert.Equal(10, data.Tracked["a"].Seconds);
    }

    [Fact]
    public void Matcher_respects_folder_boundaries_and_shared_emulators()
    {
        var games = Library.Merge(
        [
            Game("fifa") with { InstallDir = @"D:\g\FIFA" },
            Game("fifa22") with { InstallDir = @"D:\g\FIFA 22" },
            Game("ps2a") with { ProcessNames = ["pcsx2-qt"] },
            Game("ps2b") with { ProcessNames = ["pcsx2-qt"] },
        ], new HubData());
        RunningProcess[] running = [new("FIFA22", @"d:\g\fifa 22\FIFA22.exe"), new("pcsx2-qt", @"D:\p\pcsx2-qt.exe")];
        Assert.Equal(["fifa22"], GameMatcher.Match(running, games, null));
        Assert.Equal(["fifa22", "ps2b"], GameMatcher.Match(running, games, "ps2b").Order());
    }

    [Fact]
    public void Store_round_trips_and_keeps_a_damaged_file()
    {
        var folder = Directory.CreateTempSubdirectory("hub").FullName;
        try
        {
            var store = new HubStore(folder);
            var data = new HubData();
            data.OverrideFor("a").Favorite = true;
            data.Settings.StripEdge = StripEdge.Top;
            store.Save(data);
            var loaded = store.Load();
            Assert.True(loaded.Overrides["a"].Favorite);
            Assert.Equal(StripEdge.Top, loaded.Settings.StripEdge);

            File.WriteAllText(Path.Combine(folder, "hub.json"), "{ roto");
            Assert.Empty(store.Load().Overrides);
            Assert.Single(Directory.GetFiles(folder, "hub.damaged-*.json"));
        }
        finally { Directory.Delete(folder, true); }
    }
}
