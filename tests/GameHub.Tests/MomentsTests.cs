using System.Globalization;
using System.Net;
using GameHub.Core;

namespace GameHub.Tests;

public class MomentsTests
{
    private sealed class Fake(Func<string> reply, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(reply()) });
        }
    }

    private static CityPlace City => new() { Name = "Cali", Latitude = 3.43722, Longitude = -76.5225 };

    [Fact]
    public async Task Weather_uses_invariant_numbers_under_spanish_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("es-CO");
        try
        {
            var fake = new Fake(() => """{"current":{"temperature_2m":23.6,"weather_code":61,"is_day":0}}""");
            var now = await new WeatherClient(new HttpClient(fake)).GetAsync(City);

            Assert.Equal((23.6, WeatherKind.Rain, false), (now!.Celsius, now.Kind, now.IsDay));
            var request = Assert.Single(fake.Requests);
            Assert.Equal(
                "https://api.open-meteo.com/v1/forecast?latitude=3.44&longitude=-76.52&current=temperature_2m,weather_code,is_day",
                request.RequestUri!.OriginalString);
            Assert.Empty(request.Headers);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public async Task Cities_are_parsed_and_the_name_is_escaped()
    {
        var fake = new Fake(() => """
            {"results":[{"name":"Bogotá","admin1":"Distrito Capital","country":"Colombia","latitude":4.6,"longitude":-74.08},
                        {"name":"X","latitude":1,"longitude":2}]}
            """);
        var client = new WeatherClient(new HttpClient(fake));

        var cities = await client.FindCityAsync(" Bogotá & co ");

        Assert.Equal(("Bogotá", "Distrito Capital", "Colombia", 4.6), (cities[0].Name, cities[0].Region, cities[0].Country, cities[0].Latitude));
        Assert.Null(cities[1].Region);
        Assert.EndsWith("&name=Bogot%C3%A1%20%26%20co", fake.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Empty(await client.FindCityAsync("  "));
        Assert.Single(fake.Requests);
    }

    [Theory]
    [InlineData("no es json", HttpStatusCode.OK)]
    [InlineData("{}", HttpStatusCode.OK)]
    [InlineData("""{"current":{"temperature_2m":null},"results":3}""", HttpStatusCode.OK)]
    [InlineData("[]", HttpStatusCode.OK)]
    [InlineData("{}", HttpStatusCode.InternalServerError)]
    public async Task Bad_answers_give_nothing(string body, HttpStatusCode status)
    {
        var client = new WeatherClient(new HttpClient(new Fake(() => body, status)));
        Assert.Null(await client.GetAsync(City));
        Assert.Empty(await client.FindCityAsync("x"));
    }

    [Fact]
    public async Task Timeouts_give_nothing_but_cancellation_is_respected()
    {
        var client = new WeatherClient(new HttpClient(new Fake(() => throw new TaskCanceledException())));
        Assert.Null(await client.GetAsync(City));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(City, new CancellationToken(true)));
    }

    [Theory]
    [InlineData(14, 15, "dos y cuarto")]
    [InlineData(2, 50, "tres menos diez")]
    [InlineData(13, 0, "una en punto")]
    [InlineData(0, 30, "doce y media")]
    [InlineData(12, 45, "una menos cuarto")]
    [InlineData(12, 58, "una en punto")]
    [InlineData(23, 58, "doce en punto")]
    [InlineData(5, 57, "seis menos cinco")]
    [InlineData(5, 32, "cinco y media")]
    [InlineData(5, 33, "seis menos veinticinco")]
    public void Time_in_words(int hour, int minute, string words) =>
        Assert.Equal(words, Moments.InWords(new DateTime(2026, 1, 1, hour, minute, 0)));

    [Theory]
    [InlineData(4, "Buenas noches")]
    [InlineData(5, "Buenos días")]
    [InlineData(12, "Buenas tardes")]
    [InlineData(19, "Buenas noches")]
    public void Greets_by_the_hour(int hour, string greeting) =>
        Assert.Equal(greeting, Moments.Greeting(new DateTime(2026, 1, 1, hour, 0, 0)));

    [Fact]
    public void Moon_matches_known_dates()
    {
        var full = Moments.MoonPhase(new DateTime(2026, 1, 3, 10, 0, 0, DateTimeKind.Utc));
        var dark = Moments.MoonPhase(new DateTime(2026, 1, 18, 20, 0, 0, DateTimeKind.Utc));
        Assert.InRange(full, 0.47, 0.53);
        Assert.Equal("Luna llena", Moments.MoonName(full));
        Assert.Equal("Luna nueva", Moments.MoonName(dark));
        Assert.InRange(Moments.MoonPhase(new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc)), 0, 1);
        Assert.Equal("Cuarto creciente", Moments.MoonName(0.25));
        Assert.Equal("Menguante", Moments.MoonName(0.88));
    }

    [Fact]
    public void Weather_codes_have_names()
    {
        Assert.Equal("Despejado", Moments.Describe(Moments.FromCode(0)));
        Assert.Equal("Parcialmente nublado", Moments.Describe(Moments.FromCode(2)));
        Assert.Equal("Nublado", Moments.Describe(Moments.FromCode(3)));
        Assert.Equal(WeatherKind.Snow, Moments.FromCode(86));
        Assert.Equal(WeatherKind.Storm, Moments.FromCode(99));
    }
}
