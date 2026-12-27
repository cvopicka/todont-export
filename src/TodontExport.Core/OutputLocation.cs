namespace TodontExport.Core;

public static class OutputLocation
{
    /// <summary>
    /// The person's Documents folder. Falls back to the home folder when the system has no
    /// Documents folder (some Linux setups).
    /// </summary>
    public static string DefaultBaseFolder()
    {
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!string.IsNullOrEmpty(docs) && Directory.Exists(docs))
        {
            return docs;
        }
        return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    /// <summary>Unfinished export folders left by an earlier run (e.g. stopped with Ctrl+C).</summary>
    public static IReadOnlyList<string> FindUnfinished(string baseFolder)
    {
        try
        {
            return Directory.Exists(baseFolder)
                ? Directory.GetDirectories(baseFolder, "ms-todo-export-*-incomplete").Order(StringComparer.Ordinal).ToList()
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Folder name for one export, e.g. "ms-todo-export-20261128-143000" (UTC).</summary>
    public static string ExportFolderName(DateTimeOffset utcNow) =>
        "ms-todo-export-" + utcNow.UtcDateTime.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
}
