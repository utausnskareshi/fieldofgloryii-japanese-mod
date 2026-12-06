using System.Text.Json;
using System.Text.Json.Serialization;
using FoG2MedievalJP.Core.GameText;

namespace FoG2MedievalJP.Core.Patch;

/// <summary>Everything the patch installs besides the files generated from the user's own game files.</summary>
public interface IPatchAssets
{
    /// <summary>Translation files (translation/ja/**/*.json) as (relative path, content).</summary>
    IEnumerable<(string Path, Stream Content)> TranslationFiles();

    /// <summary>Opens a font by face name (e.g. "BIZUDPGothic-Regular"), or null if it is not bundled.</summary>
    Stream? OpenFont(string face);

    /// <summary>Opens a texture by file name (e.g. "lang_JPN.tga"), or null.</summary>
    Stream? OpenTexture(string name);
}

/// <summary>One translation file: translations for the entries of one game string table.</summary>
public sealed class TranslationFile
{
    /// <summary>Game-relative path of the English source table, e.g. "Data/Text/Text1.txt".</summary>
    [JsonPropertyName("source")] public string Source { get; set; } = "";

    [JsonPropertyName("entries")] public Dictionary<string, TranslationEntry> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class TranslationEntry
{
    /// <summary><see cref="TextFileFormat.Hash"/> of the English text this translation was made from.</summary>
    [JsonPropertyName("h")] public string Hash { get; set; } = "";

    [JsonPropertyName("ja")] public string Ja { get; set; } = "";

    /// <summary>
    /// True for a translation that fits only this entry (e.g. "French" is フランス語 in the language list but
    /// フランス as a side name); it is never used for other entries with the same English text.
    /// </summary>
    [JsonPropertyName("ctx")] public bool ContextSpecific { get; set; }
}

/// <summary>
/// Lookup of Japanese text for game entries. A translation is used only if the English text it was made from
/// is unchanged (same hash); otherwise any other translation of the identical English text is used; otherwise
/// the entry stays English.
/// </summary>
public sealed class TranslationSet
{
    private readonly Dictionary<string, Dictionary<string, TranslationEntry>> _byFile = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _byHash = new(StringComparer.Ordinal);

    public int EntryCount { get; private set; }

    public static TranslationSet Load(IPatchAssets assets)
    {
        var set = new TranslationSet();
        foreach (var (path, content) in assets.TranslationFiles())
        {
            using (content)
            {
                var file = JsonSerializer.Deserialize<TranslationFile>(content)
                           ?? throw new InvalidDataException($"empty translation file {path}");
                set.Add(file);
            }
        }
        return set;
    }

    public void Add(TranslationFile file)
    {
        var map = new Dictionary<string, TranslationEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, entry) in file.Entries) map.TryAdd(key, entry); // JSON gives a case-sensitive dictionary
        _byFile[NormalizePath(file.Source)] = map;
        foreach (var e in map.Values)
        {
            if (string.IsNullOrEmpty(e.Ja) || string.IsNullOrEmpty(e.Hash)) continue;
            EntryCount++;
            if (!e.ContextSpecific && !IsNameTable(file.Source)) _byHash.TryAdd(e.Hash, e.Ja);
        }
    }

    public static string NormalizePath(string path) => path.Replace('\\', '/').TrimStart('/');

    /// <summary>
    /// Name-only tables (generals, towns, fortresses) stay English: the same spelling often means something else
    /// elsewhere (the general "Jan" is not the month "Jan"), so they never take translations of other entries.
    /// Keep in sync with NAME_TABLES in tools/fog2jp.py.
    /// </summary>
    public static bool IsNameTable(string relativePath) => NormalizePath(relativePath).ToLowerInvariant()
        is "data/text/text6.txt" or "data/text/text7.txt" or "data/text/text8.txt";

    /// <summary>Returns the Japanese text for an entry, or null to keep the English text.</summary>
    public string? Lookup(string relativePath, string key, string english)
    {
        if (english.Length == 0) return null;
        var hash = TextFileFormat.Hash(english);
        if (_byFile.TryGetValue(NormalizePath(relativePath), out var map) && map.TryGetValue(key, out var e)
            && e.Hash == hash && !string.IsNullOrEmpty(e.Ja))
            return e.Ja;
        if (IsNameTable(relativePath)) return null;
        return _byHash.TryGetValue(hash, out var ja) ? ja : null;
    }
}
