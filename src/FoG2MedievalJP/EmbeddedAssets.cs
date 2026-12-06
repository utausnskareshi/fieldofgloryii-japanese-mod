using System.Reflection;
using FoG2MedievalJP.Core.Patch;

namespace FoG2MedievalJP;

/// <summary>Patch payload embedded in the executable (see the EmbeddedResource items in the project file).</summary>
internal sealed class EmbeddedAssets : IPatchAssets
{
    private readonly Assembly _assembly = typeof(EmbeddedAssets).Assembly;

    public IEnumerable<(string Path, Stream Content)> TranslationFiles()
    {
        foreach (var name in _assembly.GetManifestResourceNames())
        {
            var normalized = name.Replace('\\', '/');
            if (!normalized.StartsWith("tr/", StringComparison.Ordinal) || !normalized.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            if (Path.GetFileName(normalized).StartsWith('_')) continue; // metadata files
            var stream = _assembly.GetManifestResourceStream(name);
            if (stream != null) yield return (normalized[3..], stream);
        }
    }

    public Stream? OpenFont(string face) => _assembly.GetManifestResourceStream($"fonts/{face}.ttf");

    public Stream? OpenTexture(string name) => _assembly.GetManifestResourceStream($"textures/{name}");
}
