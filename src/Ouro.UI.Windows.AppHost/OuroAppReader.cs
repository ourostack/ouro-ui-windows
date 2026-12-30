// Reads JSON as JavaScript's JSON.parse does, so a reply means the same here as in core. System.Text.Json alone differs in three ways: it
// refuses half of an emoji, it can't read a key that is named twice, and one part that nests too deep loses the whole reply.

using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ouro.Actions;

namespace Ouro.UI.Windows;

internal static class OuroAppReader
{
    // Past every limit a check has. A list or an object deeper than this is read as an empty one, so its check still refuses it, and nothing
    // that walks what was read can run out of stack.
    private const int Deepest = OuroComposed.MaxNesting + 16;

    internal static JsonNode? Read(string text)
    {
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(WithHalvesEscaped(text)), new JsonReaderOptions { MaxDepth = int.MaxValue });
        var open = new Stack<JsonNode>();
        JsonNode? root = null;
        string? key = null;
        while (reader.Read())
        {
            JsonNode? value;
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    key = Text(ref reader);
                    continue;
                case JsonTokenType.EndObject or JsonTokenType.EndArray:
                    open.Pop();
                    continue;
                case JsonTokenType.StartObject:
                    value = new JsonObject();
                    break;
                case JsonTokenType.StartArray:
                    value = new JsonArray();
                    break;
                case JsonTokenType.String:
                    value = JsonValue.Create(Text(ref reader));
                    break;
                case JsonTokenType.Null:
                    value = null;
                    break;
                default:
                    // The element keeps a number's own text, which a time is read from.
                    value = JsonValue.Create(JsonElement.ParseValue(ref reader));
                    break;
            }
            if (open.Count == 0) root = value;
            else if (open.Peek() is JsonObject into) into[key!] = value;
            else ((JsonArray)open.Peek()).Add(value);
            if (value is not (JsonObject or JsonArray)) continue;
            if (open.Count < Deepest) open.Push(value);
            else reader.Skip();
        }
        return root;
    }

    private static string Text(ref Utf8JsonReader reader)
    {
        if (!reader.ValueIsEscaped) return reader.GetString()!;
        // GetString refuses an escape that names half of an emoji. The reader has checked every escape already.
        var written = Encoding.UTF8.GetString(reader.ValueSpan);
        var text = new StringBuilder(written.Length);
        for (var i = 0; i < written.Length; i++)
        {
            if (written[i] != '\\')
            {
                text.Append(written[i]);
                continue;
            }
            i++;
            if (written[i] == 'u')
            {
                text.Append((char)Convert.ToUInt16(written.Substring(i + 1, 4), 16));
                i += 4;
            }
            else text.Append(written[i] switch { 'b' => '\b', 'f' => '\f', 'n' => '\n', 'r' => '\r', 't' => '\t', var itself => itself });
        }
        return text.ToString();
    }

    private static readonly SearchValues<char> Halves = SearchValues.Create([.. Enumerable.Range(0xD800, 0x800).Select(c => (char)c)]);

    // UTF-8 can't hold half of an emoji, so one that stands alone is written as its escape before the text becomes bytes.
    private static string WithHalvesEscaped(string text)
    {
        var first = text.AsSpan().IndexOfAny(Halves);
        if (first < 0) return text;
        StringBuilder? escaped = null;
        var copied = 0;
        for (var i = first; i < text.Length; i++)
        {
            if (!char.IsSurrogate(text[i])) continue;
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }
            var slashes = 0;
            while (i - slashes > 0 && text[i - slashes - 1] == '\\') slashes++;
            if (slashes % 2 == 1) throw new JsonException("a backslash stands before half of an emoji, which isn't an escape");
            (escaped ??= new StringBuilder()).Append(text, copied, i - copied).Append($"\\u{(int)text[i]:x4}");
            copied = i + 1;
        }
        return escaped is null ? text : escaped.Append(text, copied, text.Length - copied).ToString();
    }
}
