using System.Globalization;
using System.Text.Json;

namespace GameHub.Core;

/// <summary>
/// The language of everything that is shown. Texts are written in Spanish in the code and that text is the key
/// to its translation, in Languages/*.json. What has no translation is shown in Spanish.
/// </summary>
public static class L
{
    /// <summary>The setting that follows the language of Windows.</summary>
    public const string Auto = "auto";
    private const string Source = "es";

    /// <summary>Each language under the name its speakers give it.</summary>
    public static readonly (string Code, string Name, string Culture)[] All =
    [
        ("es", "Español", "es"), ("en", "English", "en-US"), ("pt", "Português", "pt-BR"), ("fr", "Français", "fr-FR"),
        ("de", "Deutsch", "de-DE"), ("it", "Italiano", "it-IT"), ("zh", "中文", "zh-CN"), ("ja", "日本語", "ja-JP"),
    ];

    private sealed record Voice(string Code, CultureInfo Culture, IReadOnlyDictionary<string, string> Words);

    // Replaced as a whole, because folders are read, and their errors written, on other threads.
    private static volatile Voice _now = Make(Source);

    public static string Code => _now.Code;
    public static CultureInfo Culture => _now.Culture;

    /// <param name="setting">A code, <see cref="Auto"/>, or null for data that is older than the setting, which was all in Spanish.</param>
    public static void Use(string? setting)
    {
        var code = Resolve(setting, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        if (code != _now.Code) _now = Make(code);
    }

    /// <summary>English stands in for the languages of Windows that the hub does not speak.</summary>
    public static string Resolve(string? setting, string windows)
    {
        if (setting is null) return Source;
        if (Known(setting)) return setting;
        return Known(windows) ? windows : "en";
    }

    public static string T(string text) => _now.Words.TryGetValue(text, out var said) ? said : text;

    /// <summary>For texts with values in them: the key has {0}, {1}… in their place.</summary>
    public static string F(FormattableString text) => string.Format(Culture, T(text.Format), text.GetArguments());

    /// <summary>A text in every language, to recognise a name the hub gave whatever language it had then.</summary>
    public static IEnumerable<string> Everywhere(string text) =>
        All.Select(l => l.Code == Source ? text : Words(l.Code).GetValueOrDefault(text, text));

    public static IReadOnlyDictionary<string, string> Words(string code)
    {
        if (code == Source) return new Dictionary<string, string>();
        using var file = typeof(L).Assembly.GetManifestResourceStream($"Languages.{code}.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(file)!;
    }

    private static bool Known(string code) => All.Any(l => l.Code == code);
    private static Voice Make(string code) => new(code, CultureInfo.GetCultureInfo(All.First(l => l.Code == code).Culture), Words(code));
}
