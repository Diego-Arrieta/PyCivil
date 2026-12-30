using System.Text;

namespace PyCivil.Core.Agent;

/// <summary>
/// UTF-8 byte-bounded, surrogate-pair-safe string cutting utilities shared by the agent host,
/// run record store, and MCP server.
/// </summary>
public static class AgentTextCut
{
    private const string Ellipsis = "\n... [truncated] ...\n";
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Returns the UTF-8 byte count of <paramref name="text"/>.</summary>
    public static int Utf8Bytes(string text) => Utf8NoBom.GetByteCount(text);

    /// <summary>
    /// Keeps the start and end of <paramref name="text"/> within <paramref name="maxBytes"/> UTF-8 bytes
    /// with a marker in the middle, never splitting a UTF-16 surrogate pair.
    /// </summary>
    public static string KeepEndsOfUtf8(string text, int maxBytes)
    {
        if (string.IsNullOrEmpty(text) || maxBytes <= 0)
            return string.Empty;
        if (Utf8Bytes(text) <= maxBytes)
            return text;

        int markerBytes = Utf8Bytes(Ellipsis);
        if (maxBytes <= markerBytes + 8)
            return CutStartUtf8(text, maxBytes);

        int remaining = maxBytes - markerBytes;
        int headBudget = remaining / 2;
        int tailBudget = remaining - headBudget;

        string head = CutStartUtf8(text, headBudget);
        string tail = CutEndUtf8(text, tailBudget);
        return head + Ellipsis + tail;
    }

    /// <summary>
    /// Returns the longest prefix of <paramref name="text"/> whose JSON-escaped UTF-8 representation
    /// fits within <paramref name="maxBytes"/> bytes, never splitting a surrogate pair.
    /// </summary>
    public static string CutToJsonBytes(string text, int maxBytes)
    {
        if (string.IsNullOrEmpty(text) || maxBytes <= 0)
            return string.Empty;

        int bytes = 0;
        int index = 0;
        while (index < text.Length)
        {
            bool pair = char.IsHighSurrogate(text[index])
                && index + 1 < text.Length
                && char.IsLowSurrogate(text[index + 1]);
            int size = pair ? 4 : EscapedSize(text[index]);
            if (bytes + size > maxBytes)
                break;
            bytes += size;
            index += pair ? 2 : 1;
        }

        return text[..index];
    }

    private static string CutStartUtf8(string text, int maxBytes)
    {
        int bytes = 0;
        int index = 0;
        while (index < text.Length)
        {
            bool pair = char.IsHighSurrogate(text[index])
                && index + 1 < text.Length
                && char.IsLowSurrogate(text[index + 1]);
            int size = pair ? 4 : Utf8CharSize(text[index]);
            if (bytes + size > maxBytes)
                break;
            bytes += size;
            index += pair ? 2 : 1;
        }

        return text[..index];
    }

    private static string CutEndUtf8(string text, int maxBytes)
    {
        int bytes = 0;
        int index = text.Length;
        while (index > 0)
        {
            bool pair = char.IsLowSurrogate(text[index - 1])
                && index - 2 >= 0
                && char.IsHighSurrogate(text[index - 2]);
            int size = pair ? 4 : Utf8CharSize(text[index - 1]);
            if (bytes + size > maxBytes)
                break;
            bytes += size;
            index -= pair ? 2 : 1;
        }

        return text[index..];
    }

    private static int Utf8CharSize(char ch) =>
        ch < 0x80 ? 1 : (ch < 0x800 ? 2 : 3);

    private static int EscapedSize(char ch) => ch switch
    {
        '"' or '\\' or '\b' or '\f' or '\n' or '\r' or '\t' => 2,
        '\u0085' or '\u2028' or '\u2029' => 6,
        _ => ch < 0x20 ? 6 : Utf8CharSize(ch),
    };
}
