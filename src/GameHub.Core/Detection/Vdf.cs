using System.Text;

namespace GameHub.Core.Detection;

/// <summary>A node of a Valve KeyValues document: either a string value or a set of children.</summary>
public sealed class VdfNode
{
    private readonly Dictionary<string, VdfNode> _children = new(StringComparer.OrdinalIgnoreCase);

    public string? Value { get; private set; }
    public IReadOnlyDictionary<string, VdfNode> Children => _children;

    public VdfNode? Find(params string[] path)
    {
        VdfNode? node = this;
        foreach (var key in path)
        {
            if (!node._children.TryGetValue(key, out node)) return null;
        }
        return node;
    }

    public string? GetString(params string[] path) => Find(path)?.Value;

    internal void Set(string key, string value) => _children[key] = new VdfNode { Value = value };

    // Repeated sections are merged.
    internal VdfNode Section(string key)
    {
        if (_children.TryGetValue(key, out var existing) && existing.Value is null) return existing;
        return _children[key] = new VdfNode();
    }
}

/// <summary>Minimal parser for the text KeyValues format. Truncated input yields what was read so far.</summary>
public static class Vdf
{
    private enum TokenKind { Text, Open, Close }

    public static VdfNode Parse(string text)
    {
        var root = new VdfNode();
        var stack = new Stack<VdfNode>();
        var current = root;
        string? key = null;
        var position = 0;

        while (Next(text, ref position) is var (kind, value))
        {
            switch (kind)
            {
                case TokenKind.Open:
                    stack.Push(current);
                    current = current.Section(key ?? "");
                    key = null;
                    break;
                case TokenKind.Close:
                    if (stack.Count > 0) current = stack.Pop();
                    key = null;
                    break;
                default:
                    // Platform conditionals such as [$WIN32] are not data.
                    if (key is null && value.StartsWith("[$", StringComparison.Ordinal)) break;
                    if (key is null) key = value;
                    else
                    {
                        current.Set(key, value);
                        key = null;
                    }
                    break;
            }
        }
        return root;
    }

    public static VdfNode ParseFile(string path) => Parse(FileText.ReadShared(path));

    private static (TokenKind Kind, string Value)? Next(string text, ref int i)
    {
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]) || text[i] == '\uFEFF') i++;
            else if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
            }
            else break;
        }
        if (i >= text.Length) return null;

        if (text[i] is '{' or '}')
            return (text[i++] == '{' ? TokenKind.Open : TokenKind.Close, "");

        var builder = new StringBuilder();
        if (text[i] != '"')
        {
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}' or '"'))
                builder.Append(text[i++]);
            return (TokenKind.Text, builder.ToString());
        }

        for (i++; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                i++;
                return (TokenKind.Text, builder.ToString());
            }
            if (c == '\\' && i + 1 < text.Length)
            {
                var next = text[++i];
                builder.Append(next switch { 'n' => "\n", 't' => "\t", '\\' => "\\", '"' => "\"", _ => "\\" + next });
            }
            else builder.Append(c);
        }
        return null; // unterminated string: drop it
    }
}
