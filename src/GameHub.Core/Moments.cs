namespace GameHub.Core;

/// <summary>Small texts and figures for the widgets.</summary>
public static class Moments
{
    private const double SynodicMonth = 29.53058867;
    private static readonly DateTime KnownNewMoon = new(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);

    private static readonly string[] Hours =
        ["doce", "una", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve", "diez", "once"];

    // Indexed by five-minute step.
    private static readonly string[] Minutes =
    [
        "en punto", "y cinco", "y diez", "y cuarto", "y veinte", "y veinticinco", "y media",
        "menos veinticinco", "menos veinte", "menos cuarto", "menos diez", "menos cinco",
    ];

    private static readonly string[] Moons =
    [
        "Luna nueva", "Creciente", "Cuarto creciente", "Gibosa creciente",
        "Luna llena", "Gibosa menguante", "Cuarto menguante", "Menguante",
    ];

    public static string Describe(WeatherKind k) => k switch
    {
        WeatherKind.Clear => "Despejado",
        WeatherKind.PartlyCloudy => "Parcialmente nublado",
        WeatherKind.Fog => "Niebla",
        WeatherKind.Drizzle => "Llovizna",
        WeatherKind.Rain => "Lluvia",
        WeatherKind.Storm => "Tormenta",
        WeatherKind.Snow => "Nieve",
        _ => "Nublado",
    };

    public static WeatherKind FromCode(int wmo) => wmo switch
    {
        0 => WeatherKind.Clear,
        1 or 2 => WeatherKind.PartlyCloudy,
        45 or 48 => WeatherKind.Fog,
        >= 51 and <= 57 => WeatherKind.Drizzle,
        (>= 61 and <= 67) or (>= 80 and <= 82) => WeatherKind.Rain,
        (>= 71 and <= 77) or 85 or 86 => WeatherKind.Snow,
        >= 95 and <= 99 => WeatherKind.Storm,
        _ => WeatherKind.Cloudy,
    };

    public static string InWords(DateTime t)
    {
        var step = (int)Math.Round((t.Hour * 60 + t.Minute) / 5.0);
        var (hour, part) = (step / 12, step % 12);
        if (part > 6) hour++; // "tres menos diez" names the coming hour
        return $"{Hours[hour % 12]} {Minutes[part]}";
    }

    public static string Greeting(DateTime t) => t.Hour switch
    {
        >= 5 and < 12 => "Buenos días",
        >= 12 and < 19 => "Buenas tardes",
        _ => "Buenas noches",
    };

    /// <summary>Mean lunar cycle, within about a day: 0 new, 0.5 full.</summary>
    public static double MoonPhase(DateTime utc)
    {
        var cycles = (utc - KnownNewMoon).TotalDays / SynodicMonth;
        return cycles - Math.Floor(cycles);
    }

    public static string MoonName(double phase) => Moons[((int)Math.Round(phase * 8) % 8 + 8) % 8];
}
