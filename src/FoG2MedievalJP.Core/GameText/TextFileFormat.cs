using System.Security.Cryptography;
using System.Text;

namespace FoG2MedievalJP.Core.GameText;

/// <summary>One line of a game string table.</summary>
/// <param name="Key">String id, e.g. IDS_BACK (the engine compares keys case-insensitively).</param>
/// <param name="Value">Text between the opening quote and the closing quote, exactly as stored.</param>
public sealed record TextEntry(string Key, string Value);

/// <summary>A parsed line: either an entry or any other line (comment, blank, unparsable) kept verbatim.</summary>
public sealed record TextLine(string Raw, TextEntry? Entry);

/// <summary>
/// Reader/writer for the engine's string tables (TEXTn.TXT):
/// UTF-16LE with BOM, CRLF, lines of the form <c>KEY, "value",  // optional comment</c>.
/// <para>
/// The same parsing rule is implemented in tools/fog2jp.py; both must stay identical because the
/// translation data identifies source strings by <see cref="Hash"/> of <see cref="TextEntry.Value"/>.
/// </para>
/// </summary>
public static class TextFileFormat
{
    /// <summary>Decodes a string table file. The game ships them as UTF-16LE with BOM.</summary>
    public static string Decode(byte[] bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        // No BOM: UTF-16LE text has many zero high bytes.
        int zeros = 0, n = Math.Min(bytes.Length, 4096);
        for (int i = 1; i < n; i += 2) if (bytes[i] == 0) zeros++;
        if (n > 0 && zeros > n / 4) return Encoding.Unicode.GetString(bytes);
        return Encoding.Latin1.GetString(bytes);
    }

    /// <summary>Encodes text the way the game stores it: BOM + UTF-16LE.</summary>
    public static byte[] Encode(string text)
    {
        var body = Encoding.Unicode.GetBytes(text);
        var result = new byte[body.Length + 2];
        result[0] = 0xFF; result[1] = 0xFE;
        body.CopyTo(result, 2);
        return result;
    }

    /// <summary>Splits text into lines, keeping each line's content without its terminator.</summary>
    public static List<string> SplitLines(string text)
    {
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r' || text[i] == '\n')
            {
                lines.Add(text[start..i]);
                if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                start = i + 1;
            }
        }
        if (start < text.Length) lines.Add(text[start..]);
        return lines;
    }

    public static List<TextLine> Parse(string text) => SplitLines(text).Select(l => new TextLine(l, ParseLine(l))).ToList();

    /// <summary>
    /// Parses one line. Rule (mirrors tools/fog2jp.py):
    /// key = text before the first comma (trimmed, non-empty, no whitespace or quotes);
    /// value starts after the first quote that follows the comma and ends at the first quote that is followed by
    /// optional spaces, an optional comma and "//" (a trailing comment); without such a comment it ends at the
    /// last quote of the line (or the end of the line if there is none).
    /// </summary>
    public static TextEntry? ParseLine(string line)
    {
        var s = line.Trim();
        if (s.Length == 0 || s.StartsWith("//", StringComparison.Ordinal)) return null;
        int comma = s.IndexOf(',');
        if (comma <= 0) return null;
        var key = s[..comma].Trim();
        if (key.Length == 0 || key.Any(c => char.IsWhiteSpace(c) || c == '"')) return null;
        var rest = s[(comma + 1)..];
        int open = rest.IndexOf('"');
        if (open < 0) return null;
        int end = FindCommentQuote(rest, open + 1);
        if (end < 0)
        {
            end = rest.LastIndexOf('"');
            if (end <= open) end = rest.Length;
        }
        return new TextEntry(key, rest[(open + 1)..end]);
    }

    /// <summary>Index of a quote followed by \s*,?\s*// (start of a trailing comment), or -1.</summary>
    private static int FindCommentQuote(string rest, int from)
    {
        for (int i = rest.IndexOf('"', from); i >= 0; i = rest.IndexOf('"', i + 1))
        {
            int j = i + 1;
            while (j < rest.Length && char.IsWhiteSpace(rest[j])) j++;
            if (j < rest.Length && rest[j] == ',') j++;
            while (j < rest.Length && char.IsWhiteSpace(rest[j])) j++;
            if (j + 1 < rest.Length && rest[j] == '/' && rest[j + 1] == '/') return i;
        }
        return -1;
    }

    /// <summary>Formats an entry line. Values must not contain double quotes (the engine has no escape for them).</summary>
    public static string FormatEntry(string key, string value)
    {
        if (value.Contains('"')) throw new ArgumentException($"value of {key} contains a double quote", nameof(value));
        if (value.IndexOfAny(['\r', '\n']) >= 0) throw new ArgumentException($"value of {key} contains a line break (use ~)", nameof(value));
        return $"{key}, \"{value}\",";
    }

    /// <summary>Stable id of a source string: first 16 hex digits of SHA-256 over its UTF-8 bytes.</summary>
    public static string Hash(string value)
    {
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(value), digest);
        return Convert.ToHexStringLower(digest[..8]);
    }

    /// <summary>True for file names of base (English) string tables: TEXT&lt;n&gt;.TXT.</summary>
    public static bool IsBaseTextFileName(string fileName, out int number)
    {
        number = -1;
        if (!fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) return false;
        var stem = fileName[..^4];
        if (stem.Length < 5 || !stem.StartsWith("text", StringComparison.OrdinalIgnoreCase)) return false;
        var digits = stem[4..];
        return digits.Length <= 2 && digits.All(char.IsAsciiDigit) && int.TryParse(digits, out number);
    }
}
