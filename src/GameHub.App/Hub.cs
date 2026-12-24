using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using GameHub.Core;
using GameHub.Core.Detection;
using Microsoft.Win32;

namespace GameHub.App;

/// <summary>State shared by the strip and the stage. Lives on the UI thread.</summary>
public sealed class Hub
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "DesktopGameHub";
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    private readonly HubStore _store;
    private readonly ProcessLister _processes = new();
    private readonly SessionClock _clock = new(Interval * 3);
    private readonly DispatcherTimer _timer;
    private IReadOnlyList<DetectedGame> _detected = [];
    private string? _lastLaunched;
    private int _ticksSinceSave;
    private bool _checking;

    public Hub(HubStore store)
    {
        _store = store;
        Data = store.Load();
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Interval };
        _timer.Tick += async (_, _) => await CheckRunningAsync();
        _timer.Start();
    }

    public HubData Data { get; }
    public HubSettings Settings => Data.Settings;
    public IReadOnlyList<HubGame> Games { get; private set; } = [];
    public IReadOnlyList<string> ScanErrors { get; private set; } = [];
    public string DataFolder => _store.Folder;

    /// <summary>The list of games or their details changed.</summary>
    public event Action? GamesChanged;
    public event Action? RunningChanged;
    public event Action? SettingsChanged;
    public event Action? Launched;
    public event Action<string>? Notified;

    public string GamesFolder => Settings.GamesFolder
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Juegos");

    public bool IsRunning(string id) => _clock.Running.Contains(id);
    public void Notify(string message) => Notified?.Invoke(message);
    public HubGame? Find(string? id) => Games.FirstOrDefault(g => g.Id == id);

    public async Task RescanAsync()
    {
        var folder = GamesFolder;
        var account = Settings.SteamAccount;
        var result = await Task.Run(() =>
            new LibraryScanner().Scan(LibraryScanner.DefaultPaths(folder) with { SteamAccount = account }));
        _detected = result.Games;
        ScanErrors = result.Errors;
        Rebuild();
        await CheckRunningAsync();
    }

    public void Rebuild()
    {
        Games = Library.Merge(_detected, Data);
        GamesChanged?.Invoke();
    }

    public void Save()
    {
        try { _store.Save(Data); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notify($"No se pudieron guardar los cambios: {e.Message}");
        }
    }

    public void Edit(string id, Action<GameOverride> change)
    {
        change(Data.OverrideFor(id));
        Save();
        Rebuild();
    }

    public void ChangeSettings(Action<HubSettings> change)
    {
        change(Settings);
        Save();
        SettingsChanged?.Invoke();
    }

    public string AddManual(string title, string executable, string? arguments)
    {
        var id = "manual:" + Guid.NewGuid().ToString("N");
        Data.ManualGames.Add(new ManualGame { Id = id, Title = title, Executable = executable, Arguments = arguments });
        Save();
        Rebuild();
        return id;
    }

    public void RemoveManual(string id)
    {
        Data.ManualGames.RemoveAll(m => m.Id == id);
        Data.Overrides.Remove(id);
        Data.Tracked.Remove(id);
        Save();
        Rebuild();
    }

    public void Launch(HubGame game)
    {
        if (IsRunning(game.Id))
        {
            Notify($"{game.Title} ya está abierto.");
            return;
        }
        if (GameLauncher.Launch(game) is { } error)
        {
            Notify(error);
            return;
        }
        _lastLaunched = game.Id;
        Launched?.Invoke();
    }

    /// <summary>Downloads missing images. Returns true when at least one was found.</summary>
    public async Task<bool> FindArtworkAsync(HubGame game)
    {
        var found = await new OnlineArtwork(_store.ArtworkFolder).FindAsync(game);
        if (!found.Any) return false;
        Images.Forget(found.Cover, found.Hero, found.Logo);
        Edit(game.Id, o =>
        {
            o.Cover = found.Cover ?? o.Cover;
            o.Hero = found.Hero ?? o.Hero;
            o.Logo = found.Logo ?? o.Logo;
        });
        return true;
    }

    private async Task CheckRunningAsync()
    {
        if (_checking) return;
        _checking = true;
        try
        {
            var games = Games;
            var last = _lastLaunched;
            var running = await Task.Run(() => GameMatcher.Match(_processes.List(), games, last));
            var before = _clock.Running.Count;
            var changed = _clock.Tick(DateTimeOffset.Now, running, Data);
            if (changed || running.Count > 0 && ++_ticksSinceSave >= 6)
            {
                _ticksSinceSave = 0;
                Save();
            }
            if (!changed) return;
            RunningChanged?.Invoke();
            // Something was closed: refresh its time and its place in the list.
            if (running.Count < before) _ = RescanAsync();
        }
        finally { _checking = false; }
    }

    public bool StartsWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(RunValue) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(RunValue, $"\"{Environment.ProcessPath}\" --background");
            else key.DeleteValue(RunValue, throwOnMissingValue: false);
        }
    }

    public void OpenDataFolder()
    {
        Directory.CreateDirectory(DataFolder);
        using var p = Process.Start(new ProcessStartInfo(DataFolder) { UseShellExecute = true });
    }
}
