using System.Globalization;
using System.Text.Json;

namespace GameHub.Core;

public enum WeatherKind { Clear, PartlyCloudy, Cloudy, Fog, Drizzle, Rain, Storm, Snow }

public sealed record WeatherNow(double Celsius, WeatherKind Kind, bool IsDay, DateTimeOffset At);

/// <summary>Open-Meteo, which needs no key. Failures return nothing; only the caller's cancellation throws.</summary>
public sealed class WeatherClient(HttpClient http)
{
    public async Task<List<CityPlace>> FindCityAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var url = "https://geocoding-api.open-meteo.com/v1/search?count=6&format=json&language="
            // The service does not know every language of the hub.
            + (L.Code is "zh" or "ja" ? "en" : L.Code) + "&name="
            + Uri.EscapeDataString(text.Trim());

        return await ReadAsync(url, root => !root.TryGetProperty("results", out var results)
            ? []
            : results.EnumerateArray().Select(r => new CityPlace
            {
                Name = r.GetProperty("name").GetString()!,
                Region = Text(r, "admin1"),
                Country = Text(r, "country"),
                Latitude = r.GetProperty("latitude").GetDouble(),
                Longitude = r.GetProperty("longitude").GetDouble(),
            }).ToList(), ct) ?? [];
    }

    public Task<WeatherNow?> GetAsync(CityPlace city, CancellationToken ct = default)
    {
        // Two decimals is about a kilometre: enough for the weather, no more precise than needed.
        var url = string.Create(CultureInfo.InvariantCulture,
            $"https://api.open-meteo.com/v1/forecast?latitude={Math.Round(city.Latitude, 2)}&longitude={Math.Round(city.Longitude, 2)}&current=temperature_2m,weather_code,is_day");

        return ReadAsync(url, root =>
        {
            var current = root.GetProperty("current");
            return new WeatherNow(
                current.GetProperty("temperature_2m").GetDouble(),
                Moments.FromCode(current.GetProperty("weather_code").GetInt32()),
                current.GetProperty("is_day").GetInt32() == 1,
                DateTimeOffset.Now);
        }, ct);
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : null;

    private async Task<T?> ReadAsync<T>(string url, Func<JsonElement, T> read, CancellationToken ct) where T : class
    {
        try
        {
            using var json = JsonDocument.Parse(await http.GetStringAsync(url, ct).ConfigureAwait(false));
            return read(json.RootElement);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return null; // timeout
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException
            or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
