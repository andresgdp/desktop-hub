using GameHub.Core;

namespace GameHub.Tests;

public class LauncherTests
{
    private static HubGame Game(LaunchSpec launch) => new()
    {
        Id = "t", Title = "t", Platform = GamePlatform.Standalone, State = InstallState.Ready, Launch = launch, Artwork = new Artwork(),
    };

    [Fact]
    public async Task Starts_an_executable_with_its_arguments_and_folder()
    {
        var folder = Directory.CreateTempSubdirectory("hub").FullName;
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        Assert.Null(GameLauncher.Launch(Game(new LaunchSpec(LaunchKind.Executable, cmd, "/c echo ok> ran.txt", folder))));
        var file = Path.Combine(folder, "ran.txt");
        for (var i = 0; i < 50 && !File.Exists(file); i++) await Task.Delay(100);
        Assert.True(File.Exists(file));
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("https://example.com")]
    [InlineData("nada")]
    public void Refuses_links_that_are_not_from_a_game_platform(string uri) =>
        Assert.NotNull(GameLauncher.Launch(Game(new LaunchSpec(LaunchKind.Uri, uri))));

    [Fact]
    public void Reports_a_missing_executable() =>
        Assert.NotNull(GameLauncher.Launch(Game(new LaunchSpec(LaunchKind.Executable, @"C:\no\existe.exe"))));
}
