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
    private const string RunValue = "Desklean", FormerRunValue = "DesktopGameHub";
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    private readonly HubStore _store;
    private readonly ProcessLister _processes = new();
    private readonly SessionClock _clock = new(Interval * 3);
    private readonly DispatcherTimer _timer;
    private IReadOnlyList<DetectedGame> _detected = [];
    private string? _lastLaunched;
    private int _ticksSinceSave;
    private bool _checking, _lookingForCovers;
    private readonly DispatcherTimer _notesSoon = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _saveSoon = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private IReadOnlyList<HubItem> _scanned = [];
    private DateTime _itemsAt;
    private int _itemScan;

    public Hub(HubStore store)
    {
        _store = store;
        Data = store.Load();
        L.Use(Settings.Language);
        Notes = store.LoadNotes();
        Layout.Ensure(Settings);
        // From before they were copied.
        if (OwnImages.KeepAll(store.Folder, Data)) Save();
        _notesSoon.Tick += (_, _) => SaveNotes();
        _saveSoon.Tick += (_, _) => Save();
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Interval };
        _timer.Tick += async (_, _) => await CheckRunningAsync();
        _timer.Start();
    }

    public HubData Data { get; }
    public HubSettings Settings => Data.Settings;
    /// <summary>Boards and tasks. Whoever changes them calls <see cref="NotesChanged"/>.</summary>
    public NotesData Notes { get; }
    /// <summary>The games were looked for at least once.</summary>
    public bool Scanned { get; private set; }
    public IReadOnlyList<HubGame> Games { get; private set; } = [];
    public IReadOnlyList<string> ScanErrors { get; private set; } = [];
    public IReadOnlyList<HubItem> Items { get; private set; } = [];
    public IReadOnlyList<string> ItemErrors { get; private set; } = [];
    public HubSection? Section(string id) => Settings.Sections.FirstOrDefault(s => s.Id == id);
    public string DataFolder => _store.Folder;

    /// <summary>The list of games or their details changed.</summary>
    public event Action? GamesChanged;
    public event Action? ItemsChanged;
    public event Action? RunningChanged;
    public event Action? SettingsChanged;
    public event Action? Launched;
    public event Action<Told>? Notified;

    public string GamesFolder => Settings.GamesFolder
        ?? DefaultGamesFolder();

    private static string DefaultGamesFolder()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        // A folder that is already in use does not stop counting because the language changes.
        var names = L.Everywhere("Juegos").Prepend(L.T("Juegos")).Select(n => Path.Combine(desktop, n)).ToList();
        return names.FirstOrDefault(Directory.Exists) ?? names[0];
    }

    public bool IsRunning(string id) => _clock.Running.Contains(id);
    public void Notify(string message) => Notified?.Invoke(new Told(message));
    /// <summary>Tells what was done and offers to take it back.</summary>
    public void Undoable(string message, Action undo) => Notified?.Invoke(new Told(message, L.T("Deshacer"), undo));
    public HubGame? Find(string? id) => Games.FirstOrDefault(g => g.Id == id);

    public async Task RescanAsync()
    {
        var folder = GamesFolder;
        var account = Settings.SteamAccount;
        var result = await Task.Run(() =>
            new LibraryScanner().Scan(LibraryScanner.DefaultPaths(folder) with { SteamAccount = account }));
        _detected = result.Games;
        ScanErrors = result.Errors;
        Scanned = true;
        Rebuild();
        await CheckRunningAsync();
        _ = CompleteCoversAsync();
    }

    /// <summary>Reads the folders of the sections again. Skipped when they were read less than <paramref name="ifOlder"/> ago.</summary>
    public async Task RescanItemsAsync(TimeSpan ifOlder = default)
    {
        if (DateTime.UtcNow - _itemsAt < ifOlder) return;
        _itemsAt = DateTime.UtcNow;
        var scan = ++_itemScan;
        // A copy, because the sections can be edited meanwhile.
        var sections = Settings.Sections.Select(s => new HubSection { Id = s.Id, Name = s.Name, Kind = s.Kind, Folders = [.. s.Folders], ShowFolders = s.ShowFolders, Items = [.. s.Items], Removed = [.. s.Removed] }).ToList();
        var found = await Task.Run(() => SectionScanner.Scan(sections));
        if (scan != _itemScan) return;
        ItemErrors = found.Errors;
        if (found.Items.SequenceEqual(_scanned)) return;
        _scanned = found.Items;
        RebuildItems();
    }

    private void RebuildItems()
    {
        Items = ItemLibrary.Merge(_scanned, Data);
        ItemsChanged?.Invoke();
    }

    public void EditItem(string id, Action<ItemOverride> change)
    {
        change(Data.ItemFor(id));
        Save();
        RebuildItems();
    }

    /// <summary>Changes the sections or what is in them, and reads their folders again.</summary>
    public void EditLayout(Action<HubSettings> change)
    {
        ChangeSettings(change);
        RebuildItems();
        _ = RescanItemsAsync();
    }

    /// <summary>Ids of what a section shows, in its order.</summary>
    public List<string> Shown(HubSection section) => section.Kind == SectionKind.Games
        ? Library.InSection(Games, section, Settings.Sort).ConvertAll(g => g.Id)
        : ItemLibrary.InSection(Items, section).ConvertAll(i => i.Id);

    public int AddPaths(string sectionId, IEnumerable<string> paths)
    {
        var added = 0;
        EditLayout(s => added = Layout.AddPaths(s, Data, sectionId, paths));
        return added;
    }

    public void Rebuild()
    {
        Games = Library.Merge(_detected, Data);
        GamesChanged?.Invoke();
    }

    public void Save()
    {
        _saveSoon.Stop();
        try { _store.Save(Data); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notify(L.F($"No se pudieron guardar los cambios: {e.Message}"));
        }
    }

    /// <summary>Saves the notes once the user stops writing for a moment.</summary>
    public void NotesChanged()
    {
        _notesSoon.Stop();
        _notesSoon.Start();
    }

    /// <summary>Writes the notes now if something is waiting to be saved.</summary>
    public void SaveNotes()
    {
        if (!_notesSoon.IsEnabled) return;
        _notesSoon.Stop();
        try { _store.SaveNotes(Notes); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Notify(L.F($"No se pudieron guardar las notas: {e.Message}"));
        }
    }

    /// <summary>Removes a tab, and with it what was written there.</summary>
    public void RemoveSection(string id)
    {
        EditLayout(s => Layout.RemoveSection(s, id));
        if (Section(id) is not null) return;
        Notes.Forget(id);
        NotesChanged();
    }

    public void Edit(string id, Action<GameOverride> change)
    {
        change(Data.OverrideFor(id));
        Save();
        Rebuild();
    }

    public void Speak(string language)
    {
        L.Use(language);
        EditLayout(s => { s.Language = language; Layout.Translate(s); });
    }

    public void ChangeSettings(Action<HubSettings> change)
    {
        change(Settings);
        // A slider changes many times per second; the file is written once it rests.
        _saveSoon.Stop();
        _saveSoon.Start();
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
        if (Data.ManualGames.Find(m => m.Id == id) is not { } game) return;
        var (own, time) = (Data.Overrides.GetValueOrDefault(id), Data.Tracked.GetValueOrDefault(id));
        Data.ManualGames.RemoveAll(m => m.Id == id);
        Data.Overrides.Remove(id);
        Data.Tracked.Remove(id);
        Save();
        Rebuild();
        Undoable(L.F($"{own?.Title ?? game.Title} ya no está. El programa sigue en su sitio"), () =>
        {
            Data.ManualGames.Add(game);
            if (own is not null) Data.Overrides[id] = own;
            if (time is not null) Data.Tracked[id] = time;
            Save();
            Rebuild();
        });
    }

    /// <summary>A copy of a picture of the user's, which stays even if the original goes.</summary>
    public string? Keep(string? picture) => OwnImages.Keep(DataFolder, picture);

    /// <summary>Programs installed in this PC, to search among them. They belong to no tab.</summary>
    public IReadOnlyList<HubItem> Programs { get; private set; } = [];
    private DateTime _programsAt;

    /// <summary>True when there may be others than before.</summary>
    public async Task<bool> FindProgramsAsync()
    {
        if (DateTime.UtcNow - _programsAt < TimeSpan.FromMinutes(5)) return false;
        _programsAt = DateTime.UtcNow;
        Programs = await Task.Run(() => ProgramFinder.Find().Select(p => new HubItem { Id = "program:" + p.Path.ToLowerInvariant(), Title = p.Title, SectionId = "", Path = p.Path, Look = ItemLook.Icon }).ToList());
        return true;
    }

    // Those asked to open that have not been seen running yet, and until when they are waited for.
    private readonly Dictionary<string, DateTime> _opening = [];

    /// <summary>False when it was not opened: it already is, it is on its way, or it could not be.</summary>
    public bool Launch(HubGame game)
    {
        if (IsRunning(game.Id))
        {
            Notify(L.F($"{game.Title} ya está abierto."));
            return false;
        }
        // A launcher takes its time, and a second click would ask it twice.
        if (_opening.TryGetValue(game.Id, out var until) && until > DateTime.UtcNow)
        {
            Notify(L.F($"{game.Title} ya se está abriendo…"));
            return false;
        }
        if (GameLauncher.Launch(game) is { } error)
        {
            Notify(error);
            return false;
        }
        _opening[game.Id] = DateTime.UtcNow.AddSeconds(12);
        _lastLaunched = game.Id;
        Notify(L.F($"Abriendo {game.Title}…"));
        Launched?.Invoke();
        return true;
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

    public Task<List<CoverChoice>> CoverChoicesAsync(string title, CancellationToken ct) =>
        new OnlineArtwork(_store.ArtworkFolder).ChoicesAsync(title, ct);

    public async Task<bool> UseCoverAsync(HubGame game, CoverChoice choice)
    {
        if (await new OnlineArtwork(_store.ArtworkFolder).SaveCoverAsync(choice, game.Id) is not { } file) return false;
        Images.Forget(file);
        Edit(game.Id, o => o.Cover = file);
        return true;
    }

    /// <summary>Looks once for the cover of each game that has none, and for its background. Only an exact title is used without asking.</summary>
    public async Task CompleteCoversAsync()
    {
        if (_lookingForCovers || !Settings.AutoCovers) return;
        _lookingForCovers = true;
        try
        {
            foreach (var game in Games.Where(NeedsCover).ToList())
            {
                await FindArtworkAsync(game);
                Data.CoverSearched.Add(game.Id);
                Data.HeroSearched.Add(game.Id);
                Save();
            }
            foreach (var game in Games.Where(NeedsHero).ToList())
            {
                if (await new OnlineArtwork(_store.ArtworkFolder).FindHeroAsync(game) is { } hero)
                {
                    Images.Forget(hero);
                    Edit(game.Id, o => o.Hero = hero);
                }
                Data.HeroSearched.Add(game.Id);
                Save();
            }
        }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or IOException or System.Text.Json.JsonException)
        {
            // No connection: the next scan tries again.
        }
        finally { _lookingForCovers = false; }

        bool NeedsCover(HubGame g) => !g.IsUtility && !g.Hidden && g.Artwork.Cover is null && !Data.CoverSearched.Contains(g.Id);
        // With only a cover, the library would have nothing but a blur of it for a background.
        bool NeedsHero(HubGame g) => !g.IsUtility && !g.Hidden && g.Artwork.Hero is null && !Data.HeroSearched.Contains(g.Id);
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
            foreach (var id in running) _opening.Remove(id);
            if (!changed) return;
            RunningChanged?.Invoke();
            // Something was closed: refresh its time and its place in the list.
            if (running.Count < before) _ = RescanAsync();
        }
        finally { _checking = false; }
    }

    /// <summary>Whoever had it start with Windows under its former name keeps it so under the new one.</summary>
    public static void RenameStartup()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key?.GetValue(FormerRunValue) is not string) return;
        key.SetValue(RunValue, $"\"{Environment.ProcessPath}\" --background");
        key.DeleteValue(FormerRunValue, throwOnMissingValue: false);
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
