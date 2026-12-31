using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using GameHub.Core;

namespace GameHub.Tests;

/// <summary>They change the language of the whole process, so nothing else may run meanwhile.</summary>
[CollectionDefinition("Language", DisableParallelization = true)]
public sealed class LanguageCollection;

[Collection("Language")]
public sealed partial class LanguageTests : IDisposable
{
    public void Dispose() => L.Use("es");

    public static TheoryData<string> Translated => new(L.All.Select(l => l.Code).Where(c => c != "es"));

    [Theory, MemberData(nameof(Translated))]
    public void Every_text_of_the_code_is_translated_with_its_values(string code)
    {
        var words = L.Words(code);
        Assert.Equal(L.Words("en").Keys.Order(), words.Keys.Order());
        Assert.Empty(Texts().Except(words.Keys));
        foreach (var (text, said) in words)
        {
            Assert.False(string.IsNullOrWhiteSpace(said), text);
            Assert.Equal(Values().Matches(text).Select(m => m.Value).Order(), Values().Matches(said).Select(m => m.Value).Order());
        }
    }

    [Theory, MemberData(nameof(Translated))]
    public void Dates_and_hours_can_be_written(string code)
    {
        L.Use(code);
        foreach (var pattern in new[] { "dddd d 'de' MMMM", "d 'de' MMMM 'de' yyyy", "d 'de' MMMM", "d MMM", "dddd d" })
            Assert.Contains("14", new DateTime(2026, 3, 14).ToString(L.T(pattern), L.Culture));
        for (var minute = 0; minute < 24 * 60; minute += 5)
            Assert.DoesNotContain("{", Moments.InWords(new DateTime(2026, 1, 1).AddMinutes(minute)));
    }

    [Theory]
    [InlineData("en", 14, 45, "quarter to three")]
    [InlineData("pt", 12, 40, "vinte para a uma")]
    [InlineData("fr", 9, 30, "neuf heures et demie")]
    [InlineData("de", 15, 25, "fünf vor halb vier")]
    [InlineData("it", 13, 0, "l'una in punto")]
    [InlineData("zh", 2, 15, "两点一刻")]
    [InlineData("ja", 16, 30, "四時半")]
    public void Tells_the_time_as_each_language_does(string code, int hour, int minute, string words)
    {
        L.Use(code);
        Assert.Equal(words, Moments.InWords(new DateTime(2026, 1, 1, hour, minute, 0)));
    }

    [Fact]
    public void Follows_windows_only_when_asked()
    {
        Assert.Equal("es", L.Resolve(null, "en")); // Data from before there was a choice.
        Assert.Equal("fr", L.Resolve(L.Auto, "fr"));
        Assert.Equal("en", L.Resolve(L.Auto, "sv"));
        Assert.Equal("de", L.Resolve("de", "fr"));
    }

    [Fact]
    public void Values_take_their_place()
    {
        L.Use("en");
        Assert.Equal("2 added to Work", L.F($"{2} añadidos a {"Work"}"));
        Assert.Equal("1.5 h played", L.F($"{1.5:0.#} h jugadas"));
    }

    [Fact]
    public void Only_the_tabs_named_by_the_hub_change_their_name()
    {
        var s = new HubSettings();
        Layout.Ensure(s);
        Layout.AddSection(s, "Programas");
        Layout.AddSection(s, "Facturas");
        L.Use("en");
        Layout.Translate(s);
        Assert.Equal(["Games", "Programs", "Facturas"], s.Sections.Select(x => x.Name));
        Assert.Equal("Programas", Layout.Original("Programs"));
        L.Use("ja");
        Layout.Translate(s);
        L.Use("es");
        Layout.Translate(s);
        Assert.Equal(["Juegos", "Programas", "Facturas"], s.Sections.Select(x => x.Name));
    }

    private static HashSet<string> Texts([CallerFilePath] string here = "")
    {
        var source = Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src");
        var separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs") || f.EndsWith(".xaml"))
            .Where(f => !f.Contains($"{separator}obj{separator}") && !f.Contains($"{separator}bin{separator}"))
            .SelectMany(f => Said().Matches(File.ReadAllText(f)))
            .Select(m => m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).ToHashSet();
    }

    [GeneratedRegex("""L\.T\("([^"]+)"\)|local:Say '([^']+)'""")]
    private static partial Regex Said();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Values();
}
