using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace GameHub.Core;

public sealed record FoundArtwork(string? Cover, string? Hero, string? Logo)
{
    public bool Any => Cover is not null || Hero is not null || Logo is not null;
}

/// <summary>A possible cover. Exact means that its title is the one that was searched for.</summary>
public sealed record CoverChoice(string Title, string Source, string Url, string Preview, bool Exact, string? Product = null);

/// <summary>
/// Finds artwork by title. Epic games use the image list that the Epic launcher keeps on disk; the rest are
/// looked up in the public catalogues of Steam and the Microsoft Store. Only the title of the game is sent.
/// </summary>
public sealed class OnlineArtwork(string folder)
{
    private const long MaxBytes = 20 * 1024 * 1024;
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        return http;
    }

    public async Task<FoundArtwork> FindAsync(HubGame game, CancellationToken ct = default)
    {
        if (game.Platform == GamePlatform.Epic && await FromEpicAsync(game, ct) is { Any: true } epic) return epic;

        var appId = game.Id.StartsWith("steam:", StringComparison.Ordinal) ? game.Id[6..] : await SearchSteamAsync(game.Title, ct);
        if (appId is null)
        {
            return await FromStoreAsync(game, true, ct);
        }

        var root = $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/";
        var cover = await SaveAsync(root + "library_600x900_2x.jpg", game.Id, "cover", ct) ?? await SaveAsync(root + "library_600x900.jpg", game.Id, "cover", ct);
        var hero = await SaveAsync(root + "library_hero.jpg", game.Id, "hero", ct);
        var logo = await SaveAsync(root + "logo.png", game.Id, "logo", ct);
        if (cover is not null && hero is not null) return new FoundArtwork(cover, hero, logo);
        var store = await FromStoreAsync(game, cover is null, ct);
        return new FoundArtwork(cover ?? store.Cover, hero ?? store.Hero, logo);
    }

    /// <summary>Only the wide picture for the background of the library, for a game that already has a cover.</summary>
    public async Task<string?> FindHeroAsync(HubGame game, CancellationToken ct = default)
    {
        if (await SearchSteamAsync(game.Title, ct) is { } appId
            && await SaveAsync($"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/library_hero.jpg", game.Id, "hero", ct) is { } hero) return hero;
        return (await FromStoreAsync(game, false, ct)).Hero;
    }

    private async Task<FoundArtwork> FromStoreAsync(HubGame game, bool cover, CancellationToken ct)
    {
        if ((await FromMicrosoftAsync(game.Title, ct)).FirstOrDefault(c => c.Exact) is not { } exact) return new FoundArtwork(null, null, null);
        return new FoundArtwork(cover ? await SaveCoverAsync(exact, game.Id, ct) : null, await StoreHeroAsync(exact, game.Id, ct), null);
    }

    /// <summary>The search of the store only brings covers; the wide art is in the page of the product.</summary>
    private async Task<string?> StoreHeroAsync(CoverChoice choice, string gameId, CancellationToken ct)
    {
        if (choice.Product is not { } product) return null;
        using var response = await Http.GetAsync($"https://displaycatalog.mp.microsoft.com/v7.0/products?bigIds={Uri.EscapeDataString(product)}&market=US&languages=en-US", ct);
        if (!response.IsSuccessStatusCode) return null;
        return MicrosoftHero(await response.Content.ReadFromJsonAsync<JsonElement>(ct)) is { } url ? await SaveAsync(url, gameId, "hero", ct) : null;
    }

    /// <summary>The art without the title comes first, since the library writes it over the picture.</summary>
    public static string? MicrosoftHero(JsonElement root)
    {
        if (!root.TryGetProperty("Products", out var products) || products.ValueKind != JsonValueKind.Array) return null;
        var images = products.EnumerateArray()
            .SelectMany(p => p.TryGetProperty("LocalizedProperties", out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray() : default)
            .SelectMany(l => l.TryGetProperty("Images", out var i) && i.ValueKind == JsonValueKind.Array ? i.EnumerateArray() : default).ToList();
        foreach (var purpose in new[] { "SuperHeroArt", "TitledHeroArt" })
            foreach (var image in images)
                if (image.TryGetProperty("ImagePurpose", out var p) && p.GetString() == purpose && image.TryGetProperty("Uri", out var u) && u.GetString() is { Length: > 0 } address)
                    return (address.StartsWith("//", StringComparison.Ordinal) ? "https:" + address : address).Split('?')[0] + "?w=2560&h=1440&q=90";
        return null;
    }

    /// <summary>Covers to choose from, the most likely first. A catalogue that does not answer is left out.</summary>
    public async Task<List<CoverChoice>> ChoicesAsync(string title, CancellationToken ct = default)
    {
        static async Task<List<CoverChoice>> Try(Task<List<CoverChoice>> search)
        {
            try { return await search; }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException) { return []; }
        }
        var found = await Task.WhenAll(Try(FromSteamAsync(title, ct)), Try(FromMicrosoftAsync(title, ct)));
        return found.SelectMany(c => c).OrderByDescending(c => c.Exact).ThenByDescending(c => Closeness(c.Title, title)).Take(12).ToList();
    }

    public Task<string?> SaveCoverAsync(CoverChoice choice, string gameId, CancellationToken ct = default) =>
        SaveAsync(choice.Url, gameId, "cover", ct);

    /// <summary>Stores add words such as "PC" or "Launcher" to the same game.</summary>
    public static bool SameGame(string found, string wanted)
    {
        static string Core(string title) => Library.Fold(string.Join(' ', title.Replace('®', ' ').Replace('™', ' ').Split([' ', '(', ')', ':'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.ToLowerInvariant() is not ("pc" or "launcher" or "windows" or "for"))));
        return Core(found) is { Length: > 0 } a && a == Core(wanted);
    }

    private static double Closeness(string found, string wanted)
    {
        var a = found.Split(' ').Select(Library.Fold).Where(w => w.Length > 0).ToHashSet();
        var b = wanted.Split(' ').Select(Library.Fold).Where(w => w.Length > 0).ToHashSet();
        return a.Count == 0 || b.Count == 0 ? 0 : (double)a.Intersect(b).Count() / a.Union(b).Count();
    }

    private static async Task<List<CoverChoice>> FromSteamAsync(string title, CancellationToken ct)
    {
        var json = await Http.GetFromJsonAsync<JsonElement>(SteamSearch(title), ct);
        if (!json.TryGetProperty("items", out var items)) return [];
        var checks = items.EnumerateArray().Take(8).Select(async item =>
        {
            var name = item.GetProperty("name").GetString() ?? "";
            var root = $"https://shared.steamstatic.com/store_item_assets/steam/apps/{item.GetProperty("id").GetInt32()}/";
            // Demos, soundtracks and new games may not have a vertical cover at that address.
            foreach (var file in new[] { "library_600x900_2x.jpg", "library_600x900.jpg" })
            {
                using var request = new HttpRequestMessage(HttpMethod.Head, root + file);
                using var response = await Http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode) return new CoverChoice(name, "Steam", root + file, root + "library_600x900.jpg", SameGame(name, title));
            }
            return null;
        });
        return (await Task.WhenAll(checks)).OfType<CoverChoice>().ToList();
    }

    private static async Task<List<CoverChoice>> FromMicrosoftAsync(string title, CancellationToken ct)
    {
        var url = "https://storeedgefd.dsx.mp.microsoft.com/v9.0/pages/searchResults?market=US&locale=en-US&deviceFamily=Windows.Desktop&mediaType=games&appVersion=22203.1401.0.0&query=" + Uri.EscapeDataString(Clean(title));
        return MicrosoftCovers(await Http.GetFromJsonAsync<JsonElement>(url, ct), title);
    }

    public static List<CoverChoice> MicrosoftCovers(JsonElement root, string wanted)
    {
        var result = new List<CoverChoice>();
        void Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Array) { foreach (var child in e.EnumerateArray()) Walk(child); return; }
            if (e.ValueKind != JsonValueKind.Object) return;
            if (e.TryGetProperty("Title", out var t) && t.ValueKind == JsonValueKind.String && e.TryGetProperty("Images", out var images) && images.ValueKind == JsonValueKind.Array)
            {
                var poster = images.EnumerateArray().FirstOrDefault(i => i.TryGetProperty("ImageType", out var type) && type.ValueKind == JsonValueKind.String
                    && string.Equals(type.GetString(), "Poster", StringComparison.OrdinalIgnoreCase));
                if (poster.ValueKind == JsonValueKind.Object && poster.TryGetProperty("Url", out var u) && u.GetString() is { } address)
                {
                    if (address.StartsWith("//", StringComparison.Ordinal)) address = "https:" + address;
                    address = address.Split('?')[0];
                    if (result.All(r => !r.Url.StartsWith(address, StringComparison.Ordinal)))
                        result.Add(new CoverChoice(t.GetString()!, "Microsoft Store", address + "?w=720&h=1080&q=90", address + "?w=240&h=360&q=80", SameGame(t.GetString()!, wanted),
                            e.TryGetProperty("ProductId", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null));
                }
            }
            foreach (var p in e.EnumerateObject()) Walk(p.Value);
        }
        Walk(root);
        return result.Take(10).ToList();
    }

    private static string Clean(string title) => string.Join(' ', string.Concat(title.Select(c => char.IsLetterOrDigit(c) || c == '\'' ? c : ' ')).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static string SteamSearch(string title) => $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(Clean(title))}&l=english&cc=us";

    private static async Task<string?> SearchSteamAsync(string title, CancellationToken ct)
    {
        // The store finds nothing when the text carries symbols such as "™" or a loose hyphen.
        var url = SteamSearch(title);
        var json = await Http.GetFromJsonAsync<JsonElement>(url, ct);
        if (!json.TryGetProperty("items", out var items)) return null;
        // Only an exact title counts: a near match would put another game's cover on this one.
        var wanted = Library.Fold(title);
        foreach (var item in items.EnumerateArray())
            if (Library.Fold(item.GetProperty("name").GetString() ?? "") == wanted)
                return item.GetProperty("id").GetInt32().ToString();
        return null;
    }

    private async Task<FoundArtwork?> FromEpicAsync(HubGame game, CancellationToken ct)
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            @"Epic\EpicGamesLauncher\Data\Catalog\catcache.bin");
        if (!File.Exists(file)) return null;
        try
        {
            var text = Encoding.UTF8.GetString(Convert.FromBase64String(await File.ReadAllTextAsync(file, ct)));
            using var doc = JsonDocument.Parse(text);
            var images = EpicImages(doc.RootElement, game.Id["epic:".Length..], game.Title);
            return new FoundArtwork(
                await SaveFirstAsync(images, ["DieselGameBoxTall", "OfferImageTall"], game.Id, "cover", ct),
                await SaveFirstAsync(images, ["DieselGameBox", "OfferImageWide"], game.Id, "hero", ct),
                await SaveFirstAsync(images, ["DieselGameBoxLogo"], game.Id, "logo", ct));
        }
        catch (Exception e) when (e is FormatException or JsonException or IOException) { return null; }
    }

    public static Dictionary<string, string> EpicImages(JsonElement catalog, string appName, string title)
    {
        var result = new Dictionary<string, string>();
        foreach (var item in catalog.EnumerateArray())
        {
            var matches = item.TryGetProperty("releaseInfo", out var releases) && releases.ValueKind == JsonValueKind.Array
                    && releases.EnumerateArray().Any(r => r.TryGetProperty("appId", out var a) && a.GetString() == appName)
                || item.TryGetProperty("title", out var t) && Library.Fold(t.GetString() ?? "") == Library.Fold(title);
            if (!matches || !item.TryGetProperty("keyImages", out var images)) continue;
            foreach (var image in images.EnumerateArray())
                if (image.TryGetProperty("type", out var type) && image.TryGetProperty("url", out var url))
                    result.TryAdd(type.GetString()!, url.GetString()!);
        }
        return result;
    }

    private async Task<string?> SaveFirstAsync(Dictionary<string, string> images, string[] types, string id, string kind, CancellationToken ct)
    {
        foreach (var type in types)
            if (images.TryGetValue(type, out var url) && await SaveAsync(url, id, kind, ct) is { } path) return path;
        return null;
    }

    private async Task<string?> SaveAsync(string url, string id, string kind, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        var extension = response.Content.Headers.ContentType?.MediaType switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            _ => null,
        };
        if (!response.IsSuccessStatusCode || extension is null || response.Content.Headers.ContentLength > MaxBytes) return null;

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{SafeName(id)}-{kind}{extension}");
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        await File.WriteAllBytesAsync(path, bytes, ct);
        return path;
    }

    private static string SafeName(string id)
    {
        var name = string.Concat(id.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_'));
        return name.Length <= 80 ? name : name[^80..];
    }
}
