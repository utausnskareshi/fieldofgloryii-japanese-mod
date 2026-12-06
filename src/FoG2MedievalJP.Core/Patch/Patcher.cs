using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using FoG2MedievalJP.Core.GameText;
using FoG2MedievalJP.Core.Steam;

namespace FoG2MedievalJP.Core.Patch;

public enum PatchState
{
    /// <summary>The patch is not installed.</summary>
    NotApplied,
    /// <summary>Installed and intact.</summary>
    Applied,
    /// <summary>Installed, but the game was updated or files were reverted: apply again (or restore).</summary>
    NeedsReapply,
    /// <summary>A previous apply/restore did not finish: restore, then apply again if wanted.</summary>
    Interrupted,
}

public sealed record PatchStatus(PatchState State, IReadOnlyList<string> Reasons, PatchManifest? Manifest, bool ForeignJapaneseFiles);

public sealed record PatchProgress(int Percent, string Message);

/// <summary>Applies and removes the Japanese language patch for one game installation.</summary>
public sealed class Patcher
{
    public const string PatchFolderName = "FoG2MedievalJP_Patch";
    private const string LangPath = "Core/LANG.TXT";
    private const string FontTxtPath = "System/font.txt";
    private const string LangNameKey = "IDS_LANG_JPN";

    /// <summary>Bump when the generated files change for the same translation data (generator logic, fonts).</summary>
    private const int GeneratorRevision = 3;

    /// <summary>Suffix of the temporary file <see cref="WriteAtomic"/> writes before replacing the target.</summary>
    private const string TempSuffix = ".jptmp";

    private readonly GameInstall _install;
    private readonly IPatchAssets _assets;
    private readonly string _optionsPath;
    private readonly Action<string> _log;
    private readonly string _toolVersion;
    private readonly Func<bool> _gameRunning;

    public Patcher(GameInstall install, IPatchAssets assets, Action<string>? log = null, string? optionsPath = null,
        string toolVersion = "", Func<bool>? gameRunning = null)
    {
        _install = install;
        _assets = assets;
        _log = log ?? (_ => { });
        _optionsPath = optionsPath ?? OptionsFile.DefaultPath();
        _toolVersion = toolVersion;
        _gameRunning = gameRunning ?? IsGameRunning;
    }

    public string GameDir => _install.Directory;

    private string? _payloadHash;

    /// <summary>Fingerprint of the bundled translation data and generator revision.</summary>
    public string PayloadHash => _payloadHash ??= ComputePayloadHash();

    private string ComputePayloadHash()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes($"generator {GeneratorRevision}\n"));
        foreach (var (path, content) in _assets.TranslationFiles().OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            using (content)
            {
                hash.AppendData(Encoding.UTF8.GetBytes(path + "\n"));
                using var buffer = new MemoryStream();
                content.CopyTo(buffer);
                hash.AppendData(buffer.ToArray());
            }
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
    public string PatchDir => Path.Combine(GameDir, PatchFolderName);
    private string ManifestPath => Path.Combine(PatchDir, "manifest.json");
    private string BackupDir => Path.Combine(PatchDir, "backup");
    /// <summary>Full path of a game-relative path; never a path outside the game folder (the manifest can be edited by anyone).</summary>
    private string Full(string relative)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(GameDir)) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"ゲームフォルダの外を指すパスです: {relative}");
        return full;
    }

    public static bool IsGameRunning() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(SteamLocator.ExeName)).Length > 0;

    // ------------------------------------------------------------------ status

    public PatchStatus GetStatus()
    {
        if (!File.Exists(ManifestPath))
            return new PatchStatus(PatchState.NotApplied, [], null, HasForeignJapaneseFiles());

        PatchManifest m;
        try { m = PatchManifest.Load(ManifestPath); }
        catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException)
        {
            return new PatchStatus(PatchState.Interrupted, ["パッチの管理ファイルが壊れています。"], null, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new PatchStatus(PatchState.Interrupted, [$"パッチの管理ファイルを開けませんでした（{e.Message}）。"], null, false);
        }
        if (m.State != PatchManifest.StateApplied)
            return new PatchStatus(PatchState.Interrupted, ["前回の処理が途中で中断されています。"], m, false);

        var reasons = new List<string>();
        if (!File.Exists(Full(LangPath)) || !LangFile.HasLanguage(Latin1.Read(Full(LangPath))))
            reasons.Add("Core/LANG.TXT から日本語の登録が消えています（ゲームの更新またはファイルの整合性確認によるものと思われます）。");

        int broken = m.Created.Concat(m.Replaced).Count(f => !File.Exists(Full(f.Path)) || Sha.OfFile(Full(f.Path)) != f.Sha256);
        if (broken > 0) reasons.Add($"パッチのファイル {broken} 個が失われたか変更されています。");

        var ours = m.Created.Concat(m.Replaced).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var current = EnumerateBaseTextFiles().Select(f => f.Relative).Where(p => !ours.Contains(p)).Append(FontTxtPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool changed = m.Sources.Any(s => !File.Exists(Full(s.Key)) || Sha.OfFile(Full(s.Key)) != s.Value)
                       || current.Any(p => !m.Sources.ContainsKey(p));
        if (changed) reasons.Add("ゲームが更新されています（元の英語テキストが変更されました）。");
        if (m.PayloadHash != PayloadHash) reasons.Add("このツールの翻訳データが、適用済みのものと異なります（ツールが更新されています）。");

        return new PatchStatus(reasons.Count == 0 ? PatchState.Applied : PatchState.NeedsReapply, reasons, m, false);
    }

    private bool HasForeignJapaneseFiles()
    {
        if (File.Exists(Full("System/font_JPN.txt"))) return true;
        if (File.Exists(Full(LangPath)) && LangFile.HasLanguage(Latin1.Read(Full(LangPath)))) return true;
        var textDir = Full("Data/Text");
        return Directory.Exists(textDir) && Directory.EnumerateFiles(textDir, "*_JPN.TXT").Any();
    }

    // ------------------------------------------------------------------ generation

    internal sealed record BaseTextFile(string Relative, string FullPath, int Number);

    internal IEnumerable<BaseTextFile> EnumerateBaseTextFiles()
    {
        var patchDir = PatchDir + Path.DirectorySeparatorChar;
        foreach (var path in Directory.EnumerateFiles(GameDir, "*.txt", SearchOption.AllDirectories))
        {
            if (path.StartsWith(patchDir, StringComparison.OrdinalIgnoreCase)) continue;
            if (!TextFileFormat.IsBaseTextFileName(Path.GetFileName(path), out int n)) continue;
            yield return new BaseTextFile(Path.GetRelativePath(GameDir, path).Replace('\\', '/'), path, n);
        }
    }

    internal sealed class GeneratedPatch
    {
        public List<(string Path, byte[] Data)> Files { get; } = [];
        public Dictionary<string, string> Sources { get; } = new(StringComparer.OrdinalIgnoreCase);
        public PatchStats Stats { get; } = new();
    }

    internal GeneratedPatch Generate(IProgress<PatchProgress>? progress = null)
    {
        var gen = new GeneratedPatch();
        var translations = TranslationSet.Load(_assets);
        _log($"翻訳データ: {translations.EntryCount:N0} 件");
        var chars = new HashSet<char>();
        bool langNameExists = false;

        var files = EnumerateBaseTextFiles().OrderBy(f => f.Relative, StringComparer.OrdinalIgnoreCase).ToList();
        for (int i = 0; i < files.Count; i++)
        {
            var f = files[i];
            progress?.Report(new PatchProgress(5 + 60 * i / Math.Max(1, files.Count), $"テキスト生成中: {f.Relative}"));
            var bytes = File.ReadAllBytes(f.FullPath);
            gen.Sources[f.Relative] = Sha.Of(bytes);
            var sb = new StringBuilder(bytes.Length / 2);
            int translated = 0, substituted = 0;
            foreach (var line in TextFileFormat.Parse(TextFileFormat.Decode(bytes)))
            {
                var e = line.Entry;
                if (e == null) { sb.Append(line.Raw).Append("\r\n"); continue; }
                gen.Stats.Entries++;
                var english = GlyphFallback.Apply(e.Value);
                chars.UnionWith(english);
                if (e.Key.Equals(LangNameKey, StringComparison.OrdinalIgnoreCase)) langNameExists = true;
                var ja = translations.Lookup(f.Relative, e.Key, e.Value);
                if (ja == null)
                {
                    // stays English; letters the Japanese fonts cannot draw are replaced by look-alikes
                    if (ReferenceEquals(english, e.Value)) sb.Append(line.Raw).Append("\r\n");
                    else { sb.Append(GlyphFallback.Apply(line.Raw)).Append("\r\n"); substituted++; }
                    continue;
                }
                ja = GlyphFallback.Apply(ja);
                sb.Append(TextFileFormat.FormatEntry(e.Key, ja)).Append("\r\n");
                chars.UnionWith(ja);
                translated++;
            }
            if (translated == 0 && substituted == 0) continue; // no _JPN file: the engine falls back to the English table
            gen.Stats.TextFiles++;
            gen.Stats.Translated += translated;
            gen.Files.Add((JapanesePath(f.Relative), TextFileFormat.Encode(sb.ToString())));
        }

        if (!langNameExists)
        {
            int n = FreeTextNumber();
            gen.Files.Add(($"Data/Text/TEXT{n}.TXT", TextFileFormat.Encode(TextFileFormat.FormatEntry(LangNameKey, "Japanese") + "\r\n")));
            gen.Files.Add(($"Data/Text/TEXT{n}_JPN.TXT", TextFileFormat.Encode(TextFileFormat.FormatEntry(LangNameKey, "日本語") + "\r\n")));
            chars.UnionWith("Japanese日本語");
        }

        progress?.Report(new PatchProgress(68, "フォント設定を生成中"));
        var fontTxt = File.ReadAllBytes(Full(FontTxtPath));
        gen.Sources[FontTxtPath] = Sha.Of(fontTxt);
        gen.Files.Add(("System/font_JPN.txt", Latin1.Bytes(FontConfigBuilder.Build(Encoding.Latin1.GetString(fontTxt)))));

        var dat = CharsetBuilder.Build(chars);
        gen.Stats.Characters = CharsetBuilder.Count(dat);
        gen.Files.Add(("Core/EXTENDED.DAT", dat));

        foreach (var face in FontConfigBuilder.RequiredFaces)
        {
            using var s = _assets.OpenFont(face) ?? throw new InvalidDataException($"フォント {face} が見つかりません。");
            gen.Files.Add(($"Core/{face}.ttf", ReadAll(s)));
        }
        foreach (var tex in new[] { "lang_JPN.tga", "langicon_JPN.tga" })
        {
            using var s = _assets.OpenTexture(tex) ?? throw new InvalidDataException($"画像 {tex} が見つかりません。");
            gen.Files.Add(($"Data/UI/Textures/{tex}", ReadAll(s)));
        }
        _log($"生成: テキスト {gen.Stats.TextFiles} ファイル / 翻訳適用 {gen.Stats.Translated:N0} / {gen.Stats.Entries:N0} 項目、文字数 {gen.Stats.Characters:N0}");
        return gen;
    }

    internal static string JapanesePath(string relative)
    {
        int slash = relative.LastIndexOf('/');
        var dir = slash < 0 ? "" : relative[..(slash + 1)];
        var name = relative[(slash + 1)..];
        int dot = name.LastIndexOf('.');
        return dir + name[..dot] + "_JPN" + name[dot..];
    }

    /// <summary>A string table number not used by the game, for the file holding the language name.</summary>
    private int FreeTextNumber()
    {
        var dir = Full("Data/Text");
        var used = Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.txt").Select(p => Path.GetFileNameWithoutExtension(p))
                .Select(s => s.Split('_')[0]).Where(s => s.Length > 4 && s.StartsWith("text", StringComparison.OrdinalIgnoreCase))
                .Select(s => int.TryParse(s[4..], out var n) ? n : -1).ToHashSet()
            : [];
        foreach (var n in new[] { 60, 61, 62, 63 }.Concat(Enumerable.Range(16, 44).Reverse()))
            if (!used.Contains(n)) return n;
        throw new InvalidOperationException("空いているテキスト番号がありません。");
    }

    private static byte[] ReadAll(Stream s)
    {
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ apply

    public PatchManifest Apply(IProgress<PatchProgress>? progress = null)
    {
        if (_gameRunning()) throw new InvalidOperationException("ゲームが起動中です。ゲームを終了してから実行してください。");
        if (File.Exists(ManifestPath))
        {
            _log("適用済みのパッチをいったん元に戻してから、改めて適用します。");
            Restore(progress);
        }

        progress?.Report(new PatchProgress(2, "準備中"));
        var gen = Generate(progress);

        var m = new PatchManifest
        {
            ToolVersion = _toolVersion,
            PayloadHash = PayloadHash,
            AppliedAt = DateTimeOffset.Now,
            State = PatchManifest.StateApplying,
            BuildId = _install.BuildId,
            Sources = gen.Sources,
            Stats = gen.Stats,
        };
        var backupNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "LANG.TXT" };
        foreach (var (path, data) in gen.Files)
        {
            var full = Full(path);
            var rec = new FileRecord { Path = path, Sha256 = Sha.Of(data) };
            if (File.Exists(full))
            {
                rec.OriginalSha256 = Sha.OfFile(full);
                rec.OriginalWriteTimeUtc = File.GetLastWriteTimeUtc(full);
                var name = path.Replace('/', '_');
                for (int n = 2; !backupNames.Add(name); n++) name = $"{path.Replace('/', '_')}.{n}";
                rec.Backup = name;
                m.Replaced.Add(rec);
            }
            else m.Created.Add(rec);
        }

        var langBytes = File.ReadAllBytes(Full(LangPath));
        var langText = Encoding.Latin1.GetString(langBytes);
        byte[]? newLang = null;
        if (!LangFile.HasLanguage(langText))
        {
            newLang = Latin1.Bytes(LangFile.AddLanguage(langText));
            m.LangFile = new FileRecord
            {
                Path = LangPath, Sha256 = Sha.Of(newLang), OriginalSha256 = Sha.Of(langBytes), Backup = "LANG.TXT",
                OriginalWriteTimeUtc = File.GetLastWriteTimeUtc(Full(LangPath)),
            };
        }

        string? newOptions = null;
        var noOptions = "ゲームの設定ファイルがまだ無いため";
        if (File.Exists(_optionsPath))
        {
            var text = Latin1.Read(_optionsPath);
            var cur = OptionsFile.GetLang(text);
            int jpn = OptionsFile.CodeOf(LangFile.Code);
            newOptions = OptionsFile.SetLang(text, jpn);
            if (newOptions != null) m.Options = new OptionsRecord { Path = _optionsPath, Previous = cur, Applied = jpn };
            else noOptions = "ゲームの設定ファイルに言語の項目が無いため";
            if (newOptions == text) newOptions = null; // already Japanese: nothing to write
        }

        try
        {
            // inside the try: a failure here must not leave the patch folder behind either
            Directory.CreateDirectory(BackupDir);
            File.WriteAllText(Path.Combine(PatchDir, "README.txt"),
                "このフォルダは「Field of Glory II: Medieval 日本語化パッチ（非公式）」が使用する管理用フォルダです。\r\n" +
                "パッチを元に戻すまで削除しないでください。元に戻すにはパッチツールの「元に戻す」ボタンを使ってください。\r\n", Encoding.UTF8);
            m.Save(ManifestPath); // the plan is on disk before anything is touched

            progress?.Report(new PatchProgress(75, "バックアップ中"));
            foreach (var r in m.Replaced)
            {
                var backup = Path.Combine(BackupDir, r.Backup!);
                File.Copy(Full(r.Path), backup, overwrite: true);
                File.SetAttributes(backup, FileAttributes.Normal); // a read-only original must not make the folder undeletable
            }
            if (m.LangFile != null) File.WriteAllBytes(Path.Combine(BackupDir, m.LangFile.Backup!), langBytes);

            int done = 0;
            foreach (var (path, data) in gen.Files)
            {
                if (++done % 20 == 0) progress?.Report(new PatchProgress(78 + 17 * done / gen.Files.Count, $"書き込み中: {path}"));
                WriteAtomic(Full(path), data);
            }
            if (newLang != null) WriteAtomic(Full(LangPath), newLang);
            if (newOptions != null)
            {
                try
                {
                    WriteAtomic(_optionsPath, Latin1.Bytes(newOptions));
                    _log("ゲームの言語設定を日本語にしました。");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // e.g. a read-only OPTIONS.TXT: the language can still be chosen in the game, so the patch stays
                    m.Options = null;
                    _log($"ゲームの設定ファイルを変更できなかったため、言語設定は変更していません（ゲーム内の言語ボタンで「日本語」を選択してください）: {e.Message}");
                }
            }
            else if (m.Options == null) _log($"{noOptions}、言語設定は変更していません（ゲーム内の言語ボタンで「日本語」を選択してください）。");

            m.State = PatchManifest.StateApplied;
            m.Save(ManifestPath);
            progress?.Report(new PatchProgress(100, "日本語化が完了しました"));
            _log($"日本語化が完了しました（新規 {m.Created.Count} / 置換 {m.Replaced.Count} ファイル、LANG.TXT {(m.LangFile != null ? "変更" : "変更なし")}）。");
            return m;
        }
        catch (Exception e)
        {
            _log($"エラーのため変更を取り消します: {e.Message}");
            try { RestoreFrom(m, progress: null); }
            catch (Exception e2) { _log($"取り消し中にエラー: {e2.Message}"); }
            throw;
        }
    }

    // ------------------------------------------------------------------ restore

    /// <summary>Removes the patch; returns the number of files it had to leave as they are (each one is logged).</summary>
    public int Restore(IProgress<PatchProgress>? progress = null)
    {
        if (_gameRunning()) throw new InvalidOperationException("ゲームが起動中です。ゲームを終了してから実行してください。");
        PatchManifest? m = null;
        if (File.Exists(ManifestPath))
        {
            try { m = PatchManifest.Load(ManifestPath); }
            catch (Exception e) when (e is InvalidDataException or System.Text.Json.JsonException)
            {
                throw new InvalidDataException(
                    $"パッチの管理ファイルが壊れているため、元に戻せません。ゲームフォルダ内の {PatchFolderName} フォルダを削除してから、" +
                    "Steam でゲームのプロパティを開き「ゲームファイルの整合性を確認」を実行してください。", e);
            }
            catch (IOException e)
            {
                // e.g. held open by an antivirus scan: a temporary condition, the backups must stay
                throw new IOException(
                    "パッチの管理ファイルを開けませんでした。ウイルス対策ソフトなど、他のプログラムが使用中の可能性があります。" +
                    $"しばらく待ってから、もう一度お試しください。\n\n{e.Message}", e);
            }
        }
        if (m == null) { _log("パッチは適用されていません。"); return 0; }
        int warnings = RestoreFrom(m, progress);
        progress?.Report(new PatchProgress(100, "元に戻しました"));
        _log(warnings == 0 ? "日本語化を元に戻しました。" : $"日本語化を元に戻しました（元に戻せなかったファイル {warnings} 件。上の警告をご覧ください）。");
        return warnings;
    }

    private int RestoreFrom(PatchManifest m, IProgress<PatchProgress>? progress)
    {
        int total = m.Created.Count + m.Replaced.Count + 2, done = 0, warnings = 0;
        void Step(string msg) { if (++done % 20 == 0) progress?.Report(new PatchProgress(100 * done / total, msg)); }
        void Warn(string msg) { warnings++; _log("警告: " + msg); }

        foreach (var c in Enumerable.Reverse(m.Created))
        {
            Step($"削除中: {c.Path}");
            var full = Full(c.Path);
            DeleteStaleTemp(full);
            if (!File.Exists(full)) continue;
            if (Sha.OfFile(full) == c.Sha256) DeleteFile(full);
            else Warn($"{c.Path} はパッチ適用後に変更されているため削除しませんでした。");
        }
        foreach (var r in m.Replaced)
        {
            Step($"復元中: {r.Path}");
            RestoreReplaced(r, Warn);
        }
        if (m.LangFile != null) RestoreLangFile(m.LangFile);
        ResetLanguage(m, Warn);
        DeletePatchFolder();
        return warnings;
    }

    /// <summary>
    /// Puts back the original of a file the patch overwrote. The backup is used only if it is intact, so a backup
    /// cut short by a crash or a full disk can never replace a good file.
    /// </summary>
    private void RestoreReplaced(FileRecord r, Action<string> warn)
    {
        var full = Full(r.Path);
        DeleteStaleTemp(full);
        var current = File.Exists(full) ? Sha.OfFile(full) : null;
        if (current != null && current == r.OriginalSha256)
        {
            RestoreWriteTime(full, r.OriginalWriteTimeUtc); // the original content: never overwritten, or with the same bytes
            return;
        }
        var backup = r.Backup == null ? null : Path.Combine(BackupDir, r.Backup);
        if (backup == null || !File.Exists(backup))
        {
            // no backup yet when an apply stopped before it; otherwise it was deleted (e.g. by an antivirus)
            if (current != null && current == r.Sha256)
                warn($"{r.Path} のバックアップが見つからないため、元に戻せませんでした。Steam の「ゲームファイルの整合性を確認」で元に戻してください。");
            return;
        }
        if (current != null && current != r.Sha256)
        {
            warn($"{r.Path} はパッチ適用後に変更されているため復元しませんでした。");
            return;
        }
        var original = File.ReadAllBytes(backup);
        if (r.OriginalSha256 != null && Sha.Of(original) != r.OriginalSha256)
        {
            warn($"{r.Path} のバックアップが壊れているため復元できませんでした。Steam の「ゲームファイルの整合性を確認」で元に戻してください。");
            return;
        }
        WriteAtomic(full, original);
        RestoreWriteTime(full, r.OriginalWriteTimeUtc);
    }

    /// <summary>
    /// The game keeps "Lang JPN" even when Japanese no longer exists (wrong flag, odd UI), so the language goes back
    /// to the one before the patch, or English; it stays Japanese only if Japanese is still installed (another
    /// Japanese mod that was there before). The settings file is the user's current one, plus the one recorded when
    /// applying if the Documents folder has moved since (e.g. to OneDrive).
    /// </summary>
    private void ResetLanguage(PatchManifest m, Action<string> warn)
    {
        int jpn = OptionsFile.CodeOf(LangFile.Code), eng = OptionsFile.CodeOf("ENG");
        bool japaneseRemains = File.Exists(Full(LangPath)) && LangFile.HasLanguage(Latin1.Read(Full(LangPath)));
        int? previous = m.Options?.Previous is int p && OptionsFile.IdOf(p) != null ? p : null;
        int target = previous is int prev && (prev != jpn || japaneseRemains) ? prev : japaneseRemains ? jpn : eng;
        if (target == jpn) return;
        foreach (var path in OptionsPaths(m))
        {
            DeleteStaleTemp(path);
            try
            {
                if (!File.Exists(path)) continue;
                var text = Latin1.Read(path);
                if (OptionsFile.GetLang(text) != jpn) continue;
                WriteAtomic(path, Latin1.Bytes(OptionsFile.SetLang(text, target)!));
                _log($"ゲームの言語設定を {OptionsFile.IdOf(target)} に戻しました。");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                warn($"ゲームの設定ファイルを変更できなかったため、言語設定は日本語のままです（ゲーム内の言語ボタンで切り替えてください）: {e.Message}");
            }
        }
    }

    private IEnumerable<string> OptionsPaths(PatchManifest m)
    {
        yield return _optionsPath;
        string? recorded = null;
        try
        {
            // taken from the manifest, so only ever a file with the game's settings file name
            if (m.Options?.Path is { Length: > 0 } path && Path.GetFileName(path).Equals("OPTIONS.TXT", StringComparison.OrdinalIgnoreCase)
                && !Path.GetFullPath(path).Equals(Path.GetFullPath(_optionsPath), StringComparison.OrdinalIgnoreCase))
                recorded = Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
        if (recorded != null) yield return recorded;
    }

    /// <summary>Puts back the original Core/LANG.TXT from an intact backup, otherwise only takes the [JPN] line out.</summary>
    private void RestoreLangFile(FileRecord rec)
    {
        var full = Full(LangPath);
        DeleteStaleTemp(full);
        if (!File.Exists(full)) return;
        var cur = File.ReadAllBytes(full);
        var curHash = Sha.Of(cur);
        if (curHash == rec.OriginalSha256) return; // never changed (interrupted before) or already the original
        var backup = Path.Combine(BackupDir, rec.Backup ?? "LANG.TXT");
        if (curHash == rec.Sha256 && File.Exists(backup))
        {
            var original = File.ReadAllBytes(backup);
            if (rec.OriginalSha256 == null || Sha.Of(original) == rec.OriginalSha256)
            {
                WriteAtomic(full, original);
                RestoreWriteTime(full, rec.OriginalWriteTimeUtc);
                return;
            }
        }
        // changed since (e.g. by a game update) or no intact backup
        var text = Encoding.Latin1.GetString(cur);
        if (LangFile.HasLanguage(text)) WriteAtomic(full, Latin1.Bytes(LangFile.RemoveLanguage(text)));
    }

    /// <summary>Gives a restored file its original modification time, so the folder is exactly as before the patch.</summary>
    private void RestoreWriteTime(string path, DateTime? original)
    {
        if (original is not { } t) return;
        try { File.SetLastWriteTimeUtc(path, DateTime.SpecifyKind(t, DateTimeKind.Utc)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log($"注意: {path} の更新日時を元に戻せませんでした（内容は復元済み）: {e.Message}");
        }
    }

    /// <summary>
    /// Replaces a file through a temporary file. A replaced file keeps its attributes and creation time, so a
    /// read-only, hidden or old file looks as before (a read-only file could not be replaced otherwise).
    /// </summary>
    private static void WriteAtomic(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + TempSuffix;
        var existing = new FileInfo(path);
        FileAttributes? attributes = existing.Exists ? existing.Attributes : null;
        DateTime? created = existing.Exists ? existing.CreationTimeUtc : null;
        try
        {
            File.WriteAllBytes(tmp, data);
            if (attributes is { } a && a.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            DeleteStaleTemp(path);
            if (attributes is { } a) TrySetAttributes(path, a);
            throw;
        }
        try { if (created is { } c) File.SetCreationTimeUtc(path, c); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (attributes is { } kept) TrySetAttributes(path, kept);
    }

    private static void TrySetAttributes(string path, FileAttributes attributes)
    {
        try { if (File.Exists(path)) File.SetAttributes(path, attributes); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Deletes a file the patch created, also when someone has made it read-only since.</summary>
    private static void DeleteFile(string path)
    {
        var attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        File.Delete(path);
    }

    /// <summary>
    /// Deletes the patch folder (only the tool's own files are in it, possibly made read-only by someone). The manifest
    /// goes last: if another file cannot be deleted (held open by another program), "restore" can still be run again.
    /// </summary>
    private void DeletePatchFolder()
    {
        if (!Directory.Exists(PatchDir)) return;
        foreach (var file in Directory.EnumerateFiles(PatchDir, "*", SearchOption.AllDirectories).ToList())
            if (!file.Equals(ManifestPath, StringComparison.OrdinalIgnoreCase)) DeleteFile(file);
        foreach (var dir in Directory.EnumerateDirectories(PatchDir).ToList()) Directory.Delete(dir, recursive: true);
        if (File.Exists(ManifestPath)) DeleteFile(ManifestPath);
        Directory.Delete(PatchDir, recursive: true);
    }

    /// <summary>Removes the temporary file of a <see cref="WriteAtomic"/> that did not finish (best effort).</summary>
    private static void DeleteStaleTemp(string path)
    {
        try
        {
            var tmp = path + TempSuffix;
            if (File.Exists(tmp)) File.Delete(tmp);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
