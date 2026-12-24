using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace GameHub.Core;

public sealed record FoundArtwork(string? Cover, string? Hero, string? Logo)
{
    public bool Any => Cover is not null || Hero is not null || Logo is not null;
}

/// <summary>
/// Downloads artwork only when the user asks for it. Epic games use the image list that the
/// Epic launcher keeps on disk; the rest are looked up by title in the public Steam store.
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
        if (appId is null) return new FoundArtwork(null, null, null);

        var root = $"https://shared.steamstatic.com/store_item_assets/steam/apps/{appId}/";
        return new FoundArtwork(
            await SaveAsync(root + "library_600x900.jpg", game.Id, "cover", ct),
            await SaveAsync(root + "library_hero.jpg", game.Id, "hero", ct),
            await SaveAsync(root + "logo.png", game.Id, "logo", ct));
    }

    private static async Task<string?> SearchSteamAsync(string title, CancellationToken ct)
    {
        // The store finds nothing when the text carries symbols such as "™" or a loose hyphen.
        var term = string.Join(' ', string.Concat(title.Select(c => char.IsLetterOrDigit(c) || c == '\'' ? c : ' ')).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var url = $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(term)}&l=english&cc=us";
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
