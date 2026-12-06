using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FoG2MedievalJP.Core.Patch;

/// <summary>
/// Record of everything the patch changed, stored in &lt;game&gt;/FoG2MedievalJP_Patch/manifest.json together with
/// backups of the files it replaced. "Restore" works only from this record.
/// </summary>
public sealed class PatchManifest
{
    public const string StateApplying = "applying";
    public const string StateApplied = "applied";

    public int FormatVersion { get; set; } = 1;
    public string ToolVersion { get; set; } = "";

    /// <summary>
    /// Fingerprint of the tool's translation data and generator (<see cref="Patcher.PayloadHash"/>) at the time of
    /// applying; a different value means the tool now carries other translations and the patch should be re-applied.
    /// </summary>
    public string PayloadHash { get; set; } = "";
    public DateTimeOffset AppliedAt { get; set; }
    public string State { get; set; } = StateApplying;
    public string? BuildId { get; set; }

    /// <summary>Files that did not exist before (path relative to the game folder, SHA-256 of what we wrote).</summary>
    public List<FileRecord> Created { get; set; } = [];

    /// <summary>Files that existed and were overwritten; the original is in the backup folder.</summary>
    public List<FileRecord> Replaced { get; set; } = [];

    /// <summary>Core/LANG.TXT edit (the [JPN] line).</summary>
    public FileRecord? LangFile { get; set; }

    /// <summary>OPTIONS.TXT language preset, if the file existed.</summary>
    public OptionsRecord? Options { get; set; }

    /// <summary>SHA-256 of the game files the generated files were derived from (to detect game updates).</summary>
    public Dictionary<string, string> Sources { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public PatchStats Stats { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static PatchManifest Load(string path)
    {
        var m = JsonSerializer.Deserialize<PatchManifest>(File.ReadAllText(path)) ?? throw new InvalidDataException("empty manifest");
        // System.Text.Json fills a new dictionary and so drops the case-insensitive comparer of Sources
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in m.Sources ?? []) sources.TryAdd(key, value);
        m.Sources = sources;
        m.Validate();
        return m;
    }

    /// <summary>
    /// Rejects a manifest that is valid JSON but cannot have been written by the tool: missing lists, paths that
    /// leave the game folder, backup names with folders. Anyone who can write to the game folder can edit it.
    /// </summary>
    private void Validate()
    {
        if (Created == null || Replaced == null || Created.Contains(null!) || Replaced.Contains(null!))
            throw new InvalidDataException("file list missing or with an empty entry");
        foreach (var r in Created.Concat(Replaced))
            if (!IsSafeRelativePath(r.Path)) throw new InvalidDataException($"bad path: {r.Path}");
        foreach (var r in Replaced)
            if (!IsSafeFileName(r.Backup)) throw new InvalidDataException($"bad backup name: {r.Backup}");
        if (LangFile != null && (!IsSafeRelativePath(LangFile.Path) || LangFile.Backup != null && !IsSafeFileName(LangFile.Backup)))
            throw new InvalidDataException("bad LANG.TXT record");
        foreach (var key in Sources.Keys)
            if (!IsSafeRelativePath(key)) throw new InvalidDataException($"bad source path: {key}");
        Stats ??= new();
    }

    /// <summary>A path relative to the game folder that cannot leave it: no root, drive, "." or ".." part, no empty part.</summary>
    internal static bool IsSafeRelativePath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !System.IO.Path.IsPathRooted(path) && !path.Contains(':')
        && path.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0
        && path.Split('/', '\\').All(part => part.Length > 0 && part != "." && part != "..");

    internal static bool IsSafeFileName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name != "." && name != ".." && name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) < 0;

    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true);
    }
}

public sealed class FileRecord
{
    public string Path { get; set; } = "";
    /// <summary>SHA-256 of the content written by the patch.</summary>
    public string Sha256 { get; set; } = "";
    /// <summary>SHA-256 of the original content (replaced files and LANG.TXT).</summary>
    public string? OriginalSha256 { get; set; }
    /// <summary>Backup file name inside the backup folder.</summary>
    public string? Backup { get; set; }
    /// <summary>Modification time of the original file, given back to it on restore (replaced files and LANG.TXT).</summary>
    public DateTime? OriginalWriteTimeUtc { get; set; }
}

public sealed class OptionsRecord
{
    public string Path { get; set; } = "";
    public int? Previous { get; set; }
    public int Applied { get; set; }
}

public sealed class PatchStats
{
    public int TextFiles { get; set; }
    public int Entries { get; set; }
    public int Translated { get; set; }
    public int Characters { get; set; }
}

internal static class Sha
{
    public static string Of(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    public static string OfFile(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }
}
