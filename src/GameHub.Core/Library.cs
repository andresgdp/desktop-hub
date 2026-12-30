using System.Globalization;
using System.Text;

namespace GameHub.Core;

/// <summary>A detected or manual game with the user's corrections and playtime applied.</summary>
public sealed record HubGame
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required GamePlatform Platform { get; init; }
    public required InstallState State { get; init; }
    public required LaunchSpec Launch { get; init; }
    public required Artwork Artwork { get; init; }
    public string? InstallDir { get; init; }
    public IReadOnlyList<string> ProcessNames { get; init; } = [];
    public bool Favorite { get; init; }
    public bool Hidden { get; init; }
    public bool IsUtility { get; init; }
    public bool IsManual { get; init; }
    public double Minutes { get; init; }
    public DateTimeOffset? LastPlayed { get; init; }
}

public sealed record LibraryFilter(
    string Search = "",
    GamePlatform? Platform = null,
    bool FavoritesOnly = false,
    bool Utilities = false,
    bool Hidden = false);

public static class Library
{
    public static List<HubGame> Merge(IEnumerable<DetectedGame> detected, HubData data)
    {
        var manual = data.ManualGames.Select(m => new DetectedGame
        {
            Id = m.Id,
            Title = m.Title,
            Platform = GamePlatform.Standalone,
            State = File.Exists(m.Executable) ? InstallState.Ready : InstallState.Broken,
            Launch = new LaunchSpec(LaunchKind.Executable, m.Executable, m.Arguments, Path.GetDirectoryName(m.Executable)),
            ProcessNames = [Path.GetFileNameWithoutExtension(m.Executable)],
            Artwork = new Artwork(IconSource: m.Executable),
        });
        var manualIds = data.ManualGames.Select(m => m.Id).ToHashSet();

        return detected.Concat(manual).DistinctBy(g => g.Id)
            .Select(g => Apply(g, data, manualIds.Contains(g.Id))).ToList();
    }

    private static HubGame Apply(DetectedGame g, HubData data, bool isManual)
    {
        var o = data.Overrides.GetValueOrDefault(g.Id) ?? new GameOverride();
        var t = data.Tracked.GetValueOrDefault(g.Id);
        var launch = g.Launch;
        var state = g.State;
        var processes = g.ProcessNames;
        var art = g.Artwork;

        if (!string.IsNullOrWhiteSpace(o.Executable))
        {
            launch = new LaunchSpec(LaunchKind.Executable, o.Executable, o.Arguments, Path.GetDirectoryName(o.Executable));
            state = File.Exists(o.Executable) ? InstallState.Ready : InstallState.Broken;
            processes = [Path.GetFileNameWithoutExtension(o.Executable)];
            art = art with { IconSource = o.Executable };
        }

        var customHero = Existing(o.Hero);
        art = art with
        {
            Cover = Existing(o.Cover) ?? art.Cover,
            Hero = customHero ?? art.Hero,
            HeroBlur = customHero ?? art.HeroBlur,
            Logo = Existing(o.Logo) ?? art.Logo,
        };

        // Steam already counts its own sessions; adding ours would count them twice.
        var minutes = g.PlatformMinutes ?? (t?.Seconds ?? 0) / 60;
        DateTimeOffset? last = (g.PlatformLastPlayed, t?.LastPlayed) switch
        {
            ({ } a, { } b) => a > b ? a : b,
            var (a, b) => a ?? b,
        };

        return new HubGame
        {
            Id = g.Id,
            Title = string.IsNullOrWhiteSpace(o.Title) ? g.Title : o.Title.Trim(),
            Platform = g.Platform,
            State = state,
            Launch = launch,
            Artwork = art,
            InstallDir = g.InstallDir,
            ProcessNames = processes,
            Favorite = o.Favorite,
            Hidden = o.Hidden,
            IsUtility = o.IsUtility ?? g.IsUtility,
            IsManual = isManual,
            Minutes = minutes,
            LastPlayed = last,
        };
    }

    private static string? Existing(string? path) => File.Exists(path) ? path : null;

    public static List<HubGame> Query(IEnumerable<HubGame> games, LibraryFilter filter, SortMode sort)
    {
        var needle = Fold(filter.Search);
        var found = games.Where(g =>
            g.Hidden == filter.Hidden
            && (filter.Hidden || g.IsUtility == filter.Utilities)
            && (filter.Platform is null || g.Platform == filter.Platform)
            && (!filter.FavoritesOnly || g.Favorite)
            && (needle.Length == 0 || Fold(g.Title).Contains(needle, StringComparison.Ordinal)));

        var byName = StringComparer.Create(CultureInfo.CurrentCulture, ignoreCase: true);
        return (sort switch
        {
            SortMode.Name => found.OrderBy(g => g.Title, byName),
            SortMode.MostPlayed => found.OrderByDescending(g => g.Minutes).ThenBy(g => g.Title, byName),
            // Games that can be opened now come before the ones that cannot.
            _ => found.OrderBy(g => g.State is InstallState.Ready or InstallState.UpdatePending ? 0 : 1)
                      .ThenByDescending(g => g.LastPlayed ?? DateTimeOffset.MinValue)
                      .ThenBy(g => g.Title, byName),
        }).ToList();
    }

    /// <summary>The games of a bar: as the user arranged them, or favorites first and then as <paramref name="sort"/> says.</summary>
    public static List<HubGame> InSection(IEnumerable<HubGame> games, HubSection section, SortMode sort) =>
        Layout.InOrder(Query(games, new LibraryFilter(), sort).OrderByDescending(g => g.Favorite), section, g => g.Id, g => g.Favorite);

    /// <summary>Lowercase letters and digits only, without accents: "R.E.P.O." matches "repo".</summary>
    public static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }
}
