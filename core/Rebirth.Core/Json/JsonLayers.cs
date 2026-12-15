using System.Text;

namespace Rebirth.Json;

/// <summary>
/// One JSON document made of several laid one over another, as mods are laid over the game's own data (#4860): each
/// key is the first layer's that has it. A key a layer leaves out is looked for in the next layer, and so on to the
/// last; a key a layer gives as <c>null</c> is that layer's answer, null, and no later layer is asked. Where the layer
/// that has a key gives an object, and later layers give objects for it too, they are laid over each other in the same
/// way, key by key, so that a layer changes only the values it names however deep they lie. An array, or any value
/// that is not an object, is taken whole from the first layer that has it.
/// </summary>
/// <remarks>
/// Each value not laid over another is written as it was read, its text unchanged, so that a number keeps every digit
/// its file gives it. Keys keep the order the first layer to give them puts them in.
/// </remarks>
public static class JsonLayers
{
    /// <summary>
    /// The document <paramref name="layers"/> make, the first over the rest, each the text of a JSON document. One layer
    /// is that layer's text, unread.
    /// </summary>
    /// <exception cref="ArgumentException">No layer is given.</exception>
    /// <exception cref="JsonReadException">A layer is not JSON; the exception names the layer by its place among them.</exception>
    public static string Merge(IReadOnlyList<string> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        if (layers.Count == 0)
            throw new ArgumentException("A document is laid from one layer at least.", nameof(layers));
        if (layers.Count == 1)
            return layers[0];
        Node merged = Lay([.. layers.Select((text, at) => Parse(text, at))]);
        var written = new StringBuilder();
        Write(merged, written);
        return written.ToString();
    }

    /// <summary>A value of a document: an object's keys and values in order, or any other value's text as it was written.</summary>
    private abstract record Node;

    private sealed record ObjectNode(List<KeyValuePair<string, Node>> Members) : Node;

    /// <summary>A value that is not an object, null among them: taken whole from the first layer that gives it.</summary>
    private sealed record TextNode(string Text) : Node;

    /// <summary>The value the nodes make, the first over the rest, each a layer's value at the same place.</summary>
    private static Node Lay(IReadOnlyList<Node> layers)
    {
        if (layers[0] is not ObjectNode first)
            return layers[0];
        var objects = new List<ObjectNode> { first };
        foreach (Node below in layers.Skip(1))
        {
            // An object is laid over the objects beneath it until a value that is not one: that value is hidden whole.
            if (below is not ObjectNode next)
                break;
            objects.Add(next);
        }

        var members = new List<KeyValuePair<string, Node>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ObjectNode layer in objects)
        {
            foreach ((string key, _) in layer.Members)
            {
                if (!seen.Add(key))
                    continue;
                List<Node> values = [.. objects.Select(each => Find(each, key)).OfType<Node>()];
                members.Add(new(key, Lay(values)));
            }
        }

        return new ObjectNode(members);
    }

    /// <summary>The value <paramref name="layer"/> gives <paramref name="key"/>, or null where it leaves the key out.</summary>
    private static Node? Find(ObjectNode layer, string key)
    {
        foreach ((string name, Node value) in layer.Members)
        {
            if (name == key)
                return value;
        }

        return null;
    }

    private static void Write(Node node, StringBuilder written)
    {
        if (node is TextNode text)
        {
            written.Append(text.Text);
            return;
        }

        var members = ((ObjectNode)node).Members;
        written.Append('{');
        for (int at = 0; at < members.Count; at++)
        {
            if (at > 0)
                written.Append(',');
            WriteString(members[at].Key, written);
            written.Append(':');
            Write(members[at].Value, written);
        }

        written.Append('}');
    }

    private static void WriteString(string value, StringBuilder written)
    {
        written.Append('"');
        foreach (char each in value)
        {
            switch (each)
            {
                case '"':
                    written.Append("\\\"");
                    break;
                case '\\':
                    written.Append("\\\\");
                    break;
                default:
                    if (each < ' ')
                        written.Append($"\\u{(int)each:x4}");
                    else
                        written.Append(each);
                    break;
            }
        }

        written.Append('"');
    }

    /// <summary>The document <paramref name="text"/>, the layer at <paramref name="layer"/>: its objects read, every other value kept as its text.</summary>
    private static Node Parse(string text, int layer)
    {
        var parser = new Parser(text, layer);
        Node node = parser.Value();
        parser.SkipSpace();
        if (!parser.AtEnd)
            throw parser.Fail("has more after its value");
        return node;
    }

    /// <summary>Reads a document's values from its text, a character at a time.</summary>
    private sealed class Parser(string text, int layer)
    {
        private int _at;

        public bool AtEnd => _at >= text.Length;

        public JsonReadException Fail(string what)
        {
            int line = 1 + text.AsSpan(0, Math.Min(_at, text.Length)).Count('\n');
            return new JsonReadException($"layer {layer}", line, $"The layer {layer} {what}, at line {line}.");
        }

        public void SkipSpace()
        {
            while (_at < text.Length && (char.IsWhiteSpace(text[_at]) || text[_at] == '/'))
            {
                if (text[_at] == '/')
                    SkipComment();
                else
                    _at++;
            }
        }

        /// <summary>Skips the comment at the place reached, to the end of its line or to its close, as <see cref="JsonReader"/> does.</summary>
        private void SkipComment()
        {
            string end = text.AsSpan(_at).StartsWith("//") ? "\n"
                : text.AsSpan(_at).StartsWith("/*") ? "*/"
                : throw Fail("has a '/' that begins no comment");
            int close = text.IndexOf(end, _at + 2, StringComparison.Ordinal);
            if (close < 0 && end == "*/")
                throw Fail("ends inside a comment");
            _at = close < 0 ? text.Length : close + end.Length;
        }

        public Node Value()
        {
            SkipSpace();
            if (AtEnd)
                throw Fail("ends where a value is wanted");
            char first = text[_at];
            if (first == '{')
                return Object();
            int start = _at;
            if (first == '[')
                SkipNested();
            else if (first == '"')
                SkipString();
            else
            {
                while (_at < text.Length && text[_at] is not (',' or '}' or ']' or '/') && !char.IsWhiteSpace(text[_at]))
                    _at++;
                if (_at == start)
                    throw Fail($"has \"{first}\" where a value is wanted");
            }

            return new TextNode(text[start.._at]);
        }

        private ObjectNode Object()
        {
            _at++;
            var members = new List<KeyValuePair<string, Node>>();
            while (true)
            {
                SkipSpace();
                // An object with nothing in it, or a comma after its last value, which the reader allows.
                if (Peek() == '}')
                {
                    _at++;
                    return new ObjectNode(members);
                }

                if (Peek() != '"')
                    throw Fail("has no key where one is wanted");
                string key = ReadString();
                SkipSpace();
                if (Peek() != ':')
                    throw Fail($"has no ':' after the key \"{key}\"");
                _at++;
                if (members.Any(member => member.Key == key))
                    throw Fail($"gives the key \"{key}\" twice");
                members.Add(new(key, Value()));
                SkipSpace();
                char next = Peek();
                _at++;
                if (next == '}')
                    return new ObjectNode(members);
                if (next != ',')
                    throw Fail("has no ',' or '}' after a value");
            }
        }

        private char Peek() => AtEnd ? throw Fail("ends inside an object") : text[_at];

        /// <summary>Reads the string at the place reached, its escapes undone.</summary>
        private string ReadString()
        {
            int start = _at;
            SkipString();
            var reader = new JsonReader(text[start.._at]);
            string value = reader.ReadString();
            reader.End();
            return value;
        }

        private void SkipString()
        {
            _at++;
            while (true)
            {
                if (AtEnd)
                    throw Fail("ends inside a string");
                char each = text[_at++];
                if (each == '\\')
                    _at++;
                else if (each == '"')
                    return;
            }
        }

        /// <summary>Skips an array, and whatever it holds, whole.</summary>
        private void SkipNested()
        {
            int depth = 0;
            while (true)
            {
                if (AtEnd)
                    throw Fail("ends inside an array");
                char each = text[_at];
                if (each == '"')
                {
                    SkipString();
                    continue;
                }

                if (each == '/')
                {
                    SkipComment();
                    continue;
                }

                _at++;
                if (each is '[' or '{')
                    depth++;
                else if (each is ']' or '}' && --depth == 0)
                    return;
            }
        }
    }
}
