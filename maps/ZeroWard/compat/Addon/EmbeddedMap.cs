using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace AUMapRuntime;

// Fixed package for the NoS library. Its SHA is the SHA of the original map ZIP,
// so all players compare the same bytes regardless of the outer add-on archive.
internal sealed class MapPackage
{
    private readonly Dictionary<string, byte[]> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object> names;
    internal string FileName => "ZeroWard.zip";
    internal string Name { get; }
    internal string Sha256 { get; }

    internal MapPackage()
    {
        using var stream = typeof(MapPackage).Assembly.GetManifestResourceStream("Ward.ZeroWard.zip")
            ?? throw new InvalidDataException("Embedded Ward Zero ZIP missing.");
        using var sha = SHA256.Create();
        Sha256 = Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        foreach (var entry in archive.Entries)
        {
            if (entry.Name.Length == 0) continue;
            using var reader = new BinaryReader(entry.Open());
            var data = reader.ReadBytes(checked((int)entry.Length));
            if (data.Length != entry.Length) throw new InvalidDataException(entry.FullName);
            files.Add(Normalize(entry.FullName), data);
        }
        var manifest = Json("MapManifest.json");
        var definition = Json("MapDefinition.json");
        Name = (string)manifest["name"];
        if (Name != "tanuki.hero.zeroWard" || (string)definition["name"] != Name)
            throw new InvalidDataException("Unexpected embedded Ward Zero map ID.");
        names = (Dictionary<string, object>)definition["displayName"];
    }

    private Dictionary<string, object> Json(string name) =>
        (Dictionary<string, object>)MiniJson.Parse(Encoding.UTF8.GetString(files[name]).TrimStart('\uFEFF'));

    private static string Normalize(string path)
    {
        path = path.Replace('\\', '/');
        while (path.StartsWith("./", StringComparison.Ordinal)) path = path.Substring(2);
        return path.TrimStart('/');
    }

    internal bool Exists(string path) => files.ContainsKey(Normalize(path));
    internal byte[] Read(string path) => files.TryGetValue(Normalize(path), out var data) ? data : null;
    internal string DisplayName(string language) =>
        language != null && names.TryGetValue(language, out var name) ? (string)name : (string)names["English"];
}

internal static class MapLibrary
{
    internal static readonly List<MapPackage> All = new();

    internal static void Refresh()
    {
        if (All.Count != 0) return;
        var map = new MapPackage();
        All.Add(map);
        Log.LogInfo($"Embedded {map.FileName} name={map.Name} sha256={map.Sha256}");
    }

    internal static MapPackage Find(string sha256) => All.Find(p => p.Sha256 == sha256);
}
