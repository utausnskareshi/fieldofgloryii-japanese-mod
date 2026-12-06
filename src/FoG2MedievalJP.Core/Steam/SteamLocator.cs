using System.Text;
using Microsoft.Win32;

namespace FoG2MedievalJP.Core.Steam;

/// <summary>An installed copy of Field of Glory II: Medieval.</summary>
public sealed record GameInstall(string Directory, string? BuildId);

/// <summary>Finds the Steam installation of Field of Glory II: Medieval (app 1368870).</summary>
public static class SteamLocator
{
    public const string AppId = "1368870";
    public const string ExeName = "FOG2Medieval.exe";

    public static GameInstall? Find()
    {
        foreach (var steam in SteamRoots())
        {
            foreach (var library in LibraryFolders(steam))
            {
                var game = FromLibrary(library);
                if (game != null) return game;
            }
        }
        return null;
    }

    /// <summary>Validates a folder given explicitly (command line --game-dir).</summary>
    public static GameInstall? FromDirectory(string dir) => IsGameDirectory(dir) ? new GameInstall(ActualCase(Path.GetFullPath(dir)), null) : null;

    /// <summary>
    /// The full path with every folder spelled as it is on disk. Steam keeps its own folder in the registry in lower
    /// case (c:/program files (x86)/steam), and the window shows the game folder to the user. The path unchanged if
    /// a part cannot be read.
    /// </summary>
    internal static string ActualCase(string fullPath)
    {
        try
        {
            var root = Path.GetPathRoot(fullPath);
            if (string.IsNullOrEmpty(root)) return fullPath;
            var result = root.Length == 3 && root[1] == ':' ? char.ToUpperInvariant(root[0]) + root[1..] : root;
            foreach (var part in fullPath[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                var onDisk = part.IndexOfAny(['*', '?']) < 0 ? new DirectoryInfo(result).EnumerateFileSystemInfos(part).FirstOrDefault() : null;
                result = Path.Combine(result, onDisk?.Name ?? part);
            }
            return result;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            return fullPath;
        }
    }

    public static bool IsGameDirectory(string dir) =>
        File.Exists(Path.Combine(dir, ExeName)) && File.Exists(Path.Combine(dir, "Core", "LANG.TXT"));

    internal static IEnumerable<string> SteamRoots()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in new[]
                 {
                     ReadRegistry(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath"),
                     ReadRegistry(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                     ReadRegistry(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
                 })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            string full;
            try { full = Path.GetFullPath(candidate.Replace('/', '\\')); } catch (Exception) { continue; }
            if (Directory.Exists(full) && seen.Add(full)) yield return full;
        }
    }

    private static string? ReadRegistry(string key, string name)
    {
        try { return Registry.GetValue(key, name, null) as string; }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return null; }
    }

    internal static IEnumerable<string> LibraryFolders(string steamRoot)
    {
        var result = new List<string> { steamRoot };
        var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            try
            {
                var root = KeyValues.Parse(File.ReadAllText(vdf, Encoding.UTF8));
                var folders = root.Child("libraryfolders");
                if (folders != null)
                {
                    foreach (var entry in folders.Children)
                    {
                        // New format: "0" { "path" "D:\\SteamLibrary" ... }  Old format: "1" "D:\\SteamLibrary"
                        var path = entry.Child("path")?.Value ?? entry.Value;
                        if (!string.IsNullOrWhiteSpace(path)) result.Add(path);
                    }
                }
            }
            // unreadable (e.g. being written by Steam) or malformed: fall back to the Steam root only
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { }
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists);
    }

    internal static GameInstall? FromLibrary(string library)
    {
        var steamapps = Path.Combine(library, "steamapps");
        var acf = Path.Combine(steamapps, $"appmanifest_{AppId}.acf");
        string? installDir = null, buildId = null;
        if (File.Exists(acf))
        {
            try
            {
                var state = KeyValues.Parse(File.ReadAllText(acf, Encoding.UTF8)).Child("AppState");
                installDir = state?.Child("installdir")?.Value;
                buildId = state?.Child("buildid")?.Value;
            }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { }
        }
        foreach (var name in new[] { installDir, "Field of Glory II Medieval" })
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var dir = Path.Combine(steamapps, "common", name);
            if (IsGameDirectory(dir)) return new GameInstall(ActualCase(Path.GetFullPath(dir)), buildId);
        }
        return null;
    }
}

/// <summary>Minimal reader for Valve's text KeyValues format (libraryfolders.vdf, appmanifest_*.acf).</summary>
internal sealed class KeyValues
{
    public string Name { get; }
    public string? Value { get; }
    public List<KeyValues> Children { get; } = [];

    private KeyValues(string name, string? value) { Name = name; Value = value; }

    public KeyValues? Child(string name) => Children.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    public static KeyValues Parse(string text)
    {
        var tokens = Tokenize(text).GetEnumerator();
        var root = new KeyValues("", null);
        ReadChildren(tokens, root, topLevel: true);
        return root;
    }

    private static void ReadChildren(IEnumerator<string> tokens, KeyValues parent, bool topLevel)
    {
        while (tokens.MoveNext())
        {
            var token = tokens.Current;
            if (token == "}")
            {
                if (topLevel) throw new FormatException("unexpected }");
                return;
            }
            if (token == "{") throw new FormatException("unexpected {");
            if (!tokens.MoveNext()) throw new FormatException("missing value");
            if (tokens.Current == "{")
            {
                var node = new KeyValues(token, null);
                parent.Children.Add(node);
                ReadChildren(tokens, node, topLevel: false);
            }
            else if (tokens.Current == "}") throw new FormatException("unexpected }");
            else parent.Children.Add(new KeyValues(token, tokens.Current));
        }
        if (!topLevel) throw new FormatException("missing }");
    }

    private static IEnumerable<string> Tokenize(string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/') { while (i < text.Length && text[i] != '\n') i++; continue; }
            if (c == '{' || c == '}') { i++; yield return c.ToString(); continue; }
            if (c == '"')
            {
                var sb = new StringBuilder();
                i++;
                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        i++;
                        sb.Append(text[i] switch { 'n' => '\n', 't' => '\t', _ => text[i] });
                    }
                    else sb.Append(text[i]);
                    i++;
                }
                if (i >= text.Length) throw new FormatException("unterminated string");
                i++;
                yield return sb.ToString();
                continue;
            }
            int start = i;
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] != '"' && text[i] != '{' && text[i] != '}') i++;
            yield return text[start..i];
        }
    }
}
