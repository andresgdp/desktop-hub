namespace GameHub.Core;

/// <summary>Small texts and figures for the widgets.</summary>
public static class Moments
{
    public static string Roman(int number)
    {
        var text = "";
        foreach (var (value, letters) in new[] { (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") })
            for (; number >= value; number -= value) text += letters;
        return text;
    }

    private const double SynodicMonth = 29.53058867;
    private static readonly DateTime KnownNewMoon = new(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc);

    /// <summary>How a language says the time. The hours start at twelve; the parts go every five minutes, with {0} for the hour that runs and {1} for the coming one.</summary>
    private sealed record Speech(string[] Hours, string[] Parts, string[]? Coming = null);

    private static readonly Dictionary<string, Speech> Speeches = new()
    {
        ["es"] = new(["doce", "una", "dos", "tres", "cuatro", "cinco", "seis", "siete", "ocho", "nueve", "diez", "once"],
            ["{0} en punto", "{0} y cinco", "{0} y diez", "{0} y cuarto", "{0} y veinte", "{0} y veinticinco", "{0} y media",
             "{1} menos veinticinco", "{1} menos veinte", "{1} menos cuarto", "{1} menos diez", "{1} menos cinco"]),
        ["en"] = new(["twelve", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven"],
            ["{0} o'clock", "five past {0}", "ten past {0}", "quarter past {0}", "twenty past {0}", "twenty-five past {0}", "half past {0}",
             "twenty-five to {1}", "twenty to {1}", "quarter to {1}", "ten to {1}", "five to {1}"]),
        ["pt"] = new(["doze", "uma", "duas", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze"],
            ["{0} em ponto", "{0} e cinco", "{0} e dez", "{0} e quinze", "{0} e vinte", "{0} e vinte e cinco", "{0} e meia",
             "vinte e cinco para {1}", "vinte para {1}", "quinze para {1}", "dez para {1}", "cinco para {1}"],
            ["as doze", "a uma", "as duas", "as três", "as quatro", "as cinco", "as seis", "as sete", "as oito", "as nove", "as dez", "as onze"]),
        ["fr"] = new(["douze heures", "une heure", "deux heures", "trois heures", "quatre heures", "cinq heures", "six heures", "sept heures", "huit heures", "neuf heures", "dix heures", "onze heures"],
            ["{0} pile", "{0} cinq", "{0} dix", "{0} et quart", "{0} vingt", "{0} vingt-cinq", "{0} et demie",
             "{1} moins vingt-cinq", "{1} moins vingt", "{1} moins le quart", "{1} moins dix", "{1} moins cinq"]),
        ["de"] = new(["zwölf", "eins", "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun", "zehn", "elf"],
            ["Punkt {0}", "fünf nach {0}", "zehn nach {0}", "Viertel nach {0}", "zwanzig nach {0}", "fünf vor halb {1}", "halb {1}",
             "fünf nach halb {1}", "zwanzig vor {1}", "Viertel vor {1}", "zehn vor {1}", "fünf vor {1}"]),
        ["it"] = new(["le dodici", "l'una", "le due", "le tre", "le quattro", "le cinque", "le sei", "le sette", "le otto", "le nove", "le dieci", "le undici"],
            ["{0} in punto", "{0} e cinque", "{0} e dieci", "{0} e un quarto", "{0} e venti", "{0} e venticinque", "{0} e mezza",
             "{1} meno venticinque", "{1} meno venti", "{1} meno un quarto", "{1} meno dieci", "{1} meno cinque"]),
        ["zh"] = new(["十二点", "一点", "两点", "三点", "四点", "五点", "六点", "七点", "八点", "九点", "十点", "十一点"],
            ["{0}整", "{0}零五分", "{0}十分", "{0}一刻", "{0}二十分", "{0}二十五分", "{0}半", "{0}三十五分", "{0}四十分", "{0}三刻", "{0}五十分", "{0}五十五分"]),
        ["ja"] = new(["十二時", "一時", "二時", "三時", "四時", "五時", "六時", "七時", "八時", "九時", "十時", "十一時"],
            ["{0}ちょうど", "{0}五分", "{0}十分", "{0}十五分", "{0}二十分", "{0}二十五分", "{0}半", "{0}三十五分", "{0}四十分", "{0}四十五分", "{0}五十分", "{0}五十五分"]),
    };

    private static readonly string[] Moons =
    [
        "Luna nueva", "Creciente", "Cuarto creciente", "Gibosa creciente",
        "Luna llena", "Gibosa menguante", "Cuarto menguante", "Menguante",
    ];

    public static string Describe(WeatherKind k) => k switch
    {
        WeatherKind.Clear => L.T("Despejado"),
        WeatherKind.PartlyCloudy => L.T("Parcialmente nublado"),
        WeatherKind.Fog => L.T("Niebla"),
        WeatherKind.Drizzle => L.T("Llovizna"),
        WeatherKind.Rain => L.T("Lluvia"),
        WeatherKind.Storm => L.T("Tormenta"),
        WeatherKind.Snow => L.T("Nieve"),
        _ => L.T("Nublado"),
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
        var speech = Speeches[L.Code];
        return string.Format(speech.Parts[part], speech.Hours[hour % 12], (speech.Coming ?? speech.Hours)[(hour + 1) % 12]);
    }

    public static string Greeting(DateTime t) => t.Hour switch
    {
        >= 5 and < 12 => L.T("Buenos días"),
        >= 12 and < 19 => L.T("Buenas tardes"),
        _ => L.T("Buenas noches"),
    };

    /// <summary>Mean lunar cycle, within about a day: 0 new, 0.5 full.</summary>
    public static double MoonPhase(DateTime utc)
    {
        var cycles = (utc - KnownNewMoon).TotalDays / SynodicMonth;
        return cycles - Math.Floor(cycles);
    }

    public static string MoonName(double phase) => L.T(Moons[((int)Math.Round(phase * 8) % 8 + 8) % 8]);
}
