using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TodontExport.Core.Export;

/// <summary>
/// Creates the export's folders and files so only the person can read them: folders 700 and
/// files 600 on Linux/macOS. (On Windows, files in the user's Documents folder are already
/// private to that user.)
/// </summary>
public static class PrivateFiles
{
    private const UnixFileMode FolderMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private static readonly JsonWriterOptions JsonOptions = new()
    {
        Indented = true,
        IndentSize = 4,
        NewLine = "\n",
        // Keep "/", accents and quotes readable (like the reference's JSON_UNESCAPED_SLASHES |
        // JSON_UNESCAPED_UNICODE). Characters outside the basic plane (e.g. emoji) are still
        // written as \u escapes: valid JSON that every reader decodes to the same text.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void CreateFolder(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(path);
        }
        else
        {
            Directory.CreateDirectory(path, FolderMode);
        }
    }

    public static void WriteBytes(string path, ReadOnlySpan<byte> bytes)
    {
        using FileStream stream = Create(path);
        stream.Write(bytes);
    }

    public static void WriteJson(string path, JsonNode node)
    {
        using FileStream stream = Create(path);
        using var writer = new Utf8JsonWriter(stream, JsonOptions);
        node.WriteTo(writer);
    }

    /// <summary>Creates a new file (never overwrites one) readable only by its owner.</summary>
    private static FileStream Create(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = System.IO.FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = FileMode;
        }
        return new FileStream(path, options);
    }
}
