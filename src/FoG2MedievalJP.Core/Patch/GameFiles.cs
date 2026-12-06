using System.Text;
using System.Text.RegularExpressions;

namespace FoG2MedievalJP.Core.Patch;

/// <summary>Core/LANG.TXT: one 3-letter language id per line, e.g. [ENG]; "//" disables a line.</summary>
public static class LangFile
{
    public const string Code = "JPN";
    private static readonly Regex ActiveLine = new(@"^\s*\[(?<id>[A-Za-z]{3})\]\s*$", RegexOptions.CultureInvariant);

    public static bool HasLanguage(string text, string id = Code) =>
        Lines(text).Any(l => ActiveLine.Match(l) is { Success: true } m && m.Groups["id"].Value.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Inserts [JPN] after the last active language line (keeps every other byte of the file).</summary>
    public static string AddLanguage(string text, string id = Code)
    {
        if (HasLanguage(text, id)) return text;
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        int insertAt = -1;
        foreach (var (line, end) in LinesWithEnds(text))
            if (ActiveLine.IsMatch(line)) insertAt = end;
        if (insertAt < 0) // no active language line at all: append
            return text.Length == 0 || text.EndsWith('\n') ? text + $"[{id}]{nl}" : text + nl + $"[{id}]{nl}";
        if (text[insertAt - 1] != '\n') // the matched line is the last line and has no terminator
            return text + nl + $"[{id}]";
        return text.Insert(insertAt, $"[{id}]{nl}");
    }

    /// <summary>Removes active [JPN] lines (with their line terminator).</summary>
    public static string RemoveLanguage(string text, string id = Code)
    {
        var sb = new StringBuilder(text.Length);
        int start = 0;
        foreach (var (line, end) in LinesWithEnds(text))
        {
            var m = ActiveLine.Match(line);
            if (!(m.Success && m.Groups["id"].Value.Equals(id, StringComparison.OrdinalIgnoreCase)))
                sb.Append(text, start, end - start);
            start = end;
        }
        return sb.ToString();
    }

    private static IEnumerable<string> Lines(string text) => LinesWithEnds(text).Select(x => x.Line);

    /// <summary>Yields each line (without terminator) and the index just after its terminator.</summary>
    private static IEnumerable<(string Line, int End)> LinesWithEnds(string text)
    {
        int start = 0;
        while (start < text.Length)
        {
            int nl = text.IndexOf('\n', start);
            int end = nl < 0 ? text.Length : nl + 1;
            var line = text[start..(nl < 0 ? text.Length : nl)].TrimEnd('\r');
            yield return (line, end);
            start = end;
        }
    }
}

/// <summary>
/// Documents\My Games\FieldOfGloryMedieval\OPTIONS.TXT stores the language as "Lang &lt;n&gt;",
/// n = the three ASCII letters packed little-endian (ENG = 4673093, JPN = 5132362).
/// </summary>
public static class OptionsFile
{
    private static readonly Regex LangLine = new(@"(?m)^Lang[ \t]+(?<v>-?\d+)", RegexOptions.CultureInvariant);

    public static int CodeOf(string id) => id[0] | id[1] << 8 | id[2] << 16;

    public static string? IdOf(int code)
    {
        var chars = new[] { (char)(code & 0xFF), (char)(code >> 8 & 0xFF), (char)(code >> 16 & 0xFF) };
        return chars.All(char.IsAsciiLetterUpper) && code >> 24 == 0 ? new string(chars) : null;
    }

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "FieldOfGloryMedieval", "OPTIONS.TXT");

    public static int? GetLang(string text) => LangLine.Match(text) is { Success: true } m && int.TryParse(m.Groups["v"].Value, out var v) ? v : null;

    /// <summary>Replaces the value of the first Lang line; returns null if the file has no Lang line.</summary>
    public static string? SetLang(string text, int code)
    {
        var m = LangLine.Match(text);
        if (!m.Success) return null;
        var g = m.Groups["v"];
        return text[..g.Index] + code.ToString(System.Globalization.CultureInfo.InvariantCulture) + text[(g.Index + g.Length)..];
    }
}

/// <summary>Builds System/font_JPN.txt from the game's System/font.txt.</summary>
public static class FontConfigBuilder
{
    /// <summary>Japanese replacement for each font face used by the game (unknown faces use <see cref="DefaultFace"/>).</summary>
    public static readonly IReadOnlyDictionary<string, string> FaceMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Kingthings_Calligraphica_2"] = "ZenAntique-Regular", // titles
        ["Fondamento-Regular"] = "BIZUDPMincho-Bold",          // headings, small captions
        ["Montaga-Regular"] = "BIZUDPMincho-Bold",             // buttons
        ["AlmendraSC-Regular"] = "BIZUDPMincho-Bold",          // labels
        ["Cinzel-Regular"] = "BIZUDPMincho-Bold",              // legacy fonts still used by the engine
        ["Cinzel-Bold"] = "BIZUDPMincho-Bold",
        ["Alegreya-Medium"] = "BIZUDPGothic-Regular",          // body text, tooltips, lists
        ["Alegreya-Bold"] = "BIZUDPGothic-Bold",
        ["DroidSans"] = "BIZUDPGothic-Regular",
        ["DroidSans-Bold"] = "BIZUDPGothic-Bold",
    };

    public const string DefaultFace = "BIZUDPGothic-Regular";

    public static IEnumerable<string> RequiredFaces => FaceMap.Values.Append(DefaultFace).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Legacy font sections replaced by aliases. Every font section gets its own glyph atlas for the whole
    /// extended character set, so each removed section saves memory. Default, SmallFont, SmoothFont and
    /// BattleTextFont are referenced by the executable itself and must stay real fonts (aliasing them hangs
    /// battle loading).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> LegacyAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["TinyFont"] = "UnitInfoBodyText",
        ["BriefingFont"] = "ToolTipFont",
        ["SquadNameFont"] = "SubtitleLarge",
        ["SquadStatFont"] = "ToolTipHeaderFont",
        ["UIFont"] = "UIFontF",
        ["UnitFont"] = "Subtitle",
        ["BriefingFontF"] = "Subtitle",
        ["SmoothFontF"] = "Title",
        ["PasswordFont"] = "ToolTipFont",
    };

    private static readonly Regex Section = new(@"^\s*\[(?<name>[^\]]+)\]", RegexOptions.CultureInvariant);
    private static readonly Regex NameLine = new(@"^(?<pre>\s*name\s+)(?<face>\S+)(?<post>.*)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex AliasLine = new(@"^\s*ALIAS\s+(?<alias>[^=\s]+)=", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public static string Build(string fontTxt)
    {
        var lines = fontTxt.Replace("\r\n", "\n").Split('\n').ToList();
        // collect sections: index of header line -> name
        var sections = new List<(int Start, string Name)>();
        for (int i = 0; i < lines.Count; i++)
            if (Section.Match(lines[i]) is { Success: true } m) sections.Add((i, m.Groups["name"].Value.Trim()));
        var sectionNames = new HashSet<string>(sections.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        var existingAliases = new HashSet<string>(lines.Select(l => AliasLine.Match(l)).Where(m => m.Success).Select(m => m.Groups["alias"].Value), StringComparer.OrdinalIgnoreCase);

        // only alias legacy sections whose target exists as a real section
        var toAlias = LegacyAliases.Where(a => sectionNames.Contains(a.Key) && sectionNames.Contains(a.Value) && !LegacyAliases.ContainsKey(a.Value)).ToDictionary(a => a.Key, a => a.Value, StringComparer.OrdinalIgnoreCase);

        var output = new List<string> { "EXTENDED" };
        int lastAliasLine = -1;
        for (int i = 0; i < lines.Count; i++)
            if (AliasLine.IsMatch(lines[i])) lastAliasLine = i;
        var newAliases = toAlias.Where(a => !existingAliases.Contains(a.Key)).Select(a => $"ALIAS {a.Key}={a.Value}").ToList();
        if (lastAliasLine < 0) output.AddRange(newAliases); // no ALIAS block in the file: put them at the top

        bool skipping = false;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var sm = Section.Match(line);
            if (sm.Success) skipping = toAlias.ContainsKey(sm.Groups["name"].Value.Trim());
            // ALIAS lines do not belong to a section: they stay even inside a section that becomes an alias
            if (skipping && !AliasLine.IsMatch(line)) continue;
            if (line.Trim().Equals("EXTENDED", StringComparison.OrdinalIgnoreCase)) continue;
            var nm = NameLine.Match(line);
            if (nm.Success)
            {
                var face = nm.Groups["face"].Value;
                line = nm.Groups["pre"].Value + (FaceMap.TryGetValue(face, out var jp) ? jp : DefaultFace) + nm.Groups["post"].Value;
            }
            output.Add(line);
            if (i == lastAliasLine) output.AddRange(newAliases);
        }
        // make sure the file ends with exactly one newline, CRLF like the original
        while (output.Count > 1 && output[^1].Length == 0) output.RemoveAt(output.Count - 1);
        return string.Join("\r\n", output) + "\r\n";
    }
}

/// <summary>Core/EXTENDED.DAT: the characters the engine rasterises for "EXTENDED" fonts, as ascending UTF-16 code units.</summary>
public static class CharsetBuilder
{
    /// <summary>Characters always included besides the ones found in the text files.</summary>
    public static IEnumerable<char> BaseCharacters()
    {
        foreach (var c in "\t\n\r") yield return c;
        for (char c = ' '; c <= '~'; c++) yield return c;
        for (char c = ' '; c <= 'ÿ'; c++) yield return c;
        foreach (var c in "–—‘’“”…•€™　、。「」『』・ー！（）：？〜")
            yield return c;
    }

    public static byte[] Build(IEnumerable<char> chars)
    {
        var set = new SortedSet<char>(BaseCharacters());
        foreach (var c in chars)
            if (c != '﻿' && !char.IsSurrogate(c)) set.Add(c);
        var bytes = new byte[set.Count * 2];
        int i = 0;
        foreach (var c in set) { bytes[i++] = (byte)c; bytes[i++] = (byte)(c >> 8); }
        return bytes;
    }

    public static int Count(byte[] dat) => dat.Length / 2;
}

/// <summary>
/// Replaces characters that the bundled fonts cannot draw (the game shows nothing for them) by look-alikes they
/// can draw. Zen Antique, the title font, lacks the fullwidth tilde and hyphen used in year ranges and labels;
/// BIZ UD lacks the comma-below letters and transliteration marks of a few names that stay English
/// (București, Târgoviște, ...).
/// </summary>
public static class GlyphFallback
{
    private static readonly Dictionary<char, char> Map = new()
    {
        ['\uFF5E'] = '\u301C', // ～ FULLWIDTH TILDE -> 〜 WAVE DASH (the same JIS character)
        ['\uFF0D'] = '\u2212', // － FULLWIDTH HYPHEN-MINUS -> − MINUS SIGN (the same JIS character)
        ['\u2015'] = '\u2014', // ― HORIZONTAL BAR -> — EM DASH
        ['\u0218'] = '\u015E', // Ș -> Ş
        ['\u0219'] = '\u015F', // ș -> ş
        ['\u021A'] = '\u0162', // Ț -> Ţ
        ['\u021B'] = '\u0163', // ț -> ţ
        ['\u02BB'] = '\u2018', // ʻ -> ‘
        ['\u02BF'] = '\u2018', // ʿ -> ‘
        ['\u02BE'] = '\u2019', // ʾ -> ’
        ['\u1E2B'] = 'h',      // ḫ -> h
    };

    /// <summary>The text with every such character replaced; the same instance if there is none.</summary>
    public static string Apply(string text)
    {
        char[]? result = null;
        for (int i = 0; i < text.Length; i++)
        {
            if (!Map.TryGetValue(text[i], out var replacement)) continue;
            result ??= text.ToCharArray();
            result[i] = replacement;
        }
        return result == null ? text : new string(result);
    }
}

internal static class Latin1
{
    public static string Read(string path) => Encoding.Latin1.GetString(File.ReadAllBytes(path));
    public static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);
}
