using GameHub.Core.Detection;

namespace GameHub.Tests.Detection;

public class VdfTests
{
    [Fact]
    public void ParsesNestedSectionsCaseInsensitivelyAndSkipsComments()
    {
        var root = Vdf.Parse("// header\n\"Root\"\n{\n \"Child\" { \"Key\" \"value\" } // tail\n \"other\" \"2\"\n}");
        Assert.Equal("value", root.GetString("root", "CHILD", "key"));
        Assert.Equal("2", root.GetString("Root", "Other"));
        Assert.Null(root.GetString("Root", "missing", "key"));
    }

    [Fact]
    public void UnescapesBackslashesAndQuotes()
    {
        var root = Vdf.Parse("\"path\" \"D:\\\\Steam\"\n\"name\" \"a \\\"quoted\\\" word\"");
        Assert.Equal(@"D:\Steam", root.GetString("path"));
        Assert.Equal("a \"quoted\" word", root.GetString("name"));
    }

    [Theory]
    [InlineData("\"a\" { \"b\" { \"c\" \"1\" \"d\" \"unterm")]
    [InlineData("\"a\" { \"b\" { \"c\" \"1\" \"d\"")]
    [InlineData("\"a\" { \"b\" { \"c\" \"1\" \"d\" \"x\\")]
    public void TruncatedInputKeepsCompletePairs(string text)
    {
        var root = Vdf.Parse(text);
        Assert.Equal("1", root.GetString("a", "b", "c"));
        Assert.Null(root.GetString("a", "b", "d"));
    }

    [Fact]
    public void StrayBracesDoNotThrow() => Assert.Equal("1", Vdf.Parse("} } \"k\" \"1\" {").GetString("k"));
}
