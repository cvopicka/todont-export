using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace TodontExport.Core.Export;

/// <summary>
/// manifest.json: counts plus the SHA-256 of every file in the export folder (except the
/// manifest itself), keyed by relative path with "/" on every OS, sorted ordinally.
/// </summary>
public static class Manifest
{
    public const string FileName = "manifest.json";

    public static void Write(string folder, string exportedAt, ExportCounts counts)
    {
        var hashes = new JsonObject();
        IEnumerable<string> files = Directory
            .EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/'))
            .Where(rel => rel != FileName)
            .OrderBy(rel => rel, StringComparer.Ordinal);
        foreach (string rel in files)
        {
            hashes[rel] = HashFile(Path.Combine(folder, rel));
        }

        var manifest = new JsonObject
        {
            ["exportedAt"] = exportedAt,
            ["counts"] = new JsonObject
            {
                ["lists"] = counts.Lists,
                ["tasks"] = counts.Tasks,
                ["completed"] = counts.Completed,
                ["steps"] = counts.Steps,
                ["attachments"] = counts.Attachments,
                ["linkedResources"] = counts.LinkedResources,
                ["problems"] = counts.Problems,
            },
            ["sha256"] = hashes,
        };
        PrivateFiles.WriteJson(Path.Combine(folder, FileName), manifest);
    }

    public static string HashFile(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
