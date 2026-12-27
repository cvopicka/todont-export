using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using TodontExport.Core.Export;

namespace TodontExport.Core.Readable;

/// <summary>The text at the top of the web page and the plain-text copy.</summary>
internal sealed record ReadableHeader(string Title, IReadOnlyList<string> Lines);

/// <summary>
/// Writes the readable copies chosen by the person: one file per format with all lists
/// ("todo-lists.html/.csv/.md") plus the same copies one file per list in the "lists" folder.
/// </summary>
public static class ReadableCopyWriter
{
    public const string AllListsName = "todo-lists";
    public const string PerListFolder = "lists";

    /// <summary>Returns the written files, relative to <paramref name="folder"/>, with "/" separators.</summary>
    public static IReadOnlyList<string> Write(
        string folder, JsonObject export, ReadableCopies copies, TimeZoneInfo timeZone, DateTimeOffset exportedAt)
    {
        var written = new List<string>();
        if (copies == ReadableCopies.None)
        {
            return written;
        }

        List<RList> lists = ReadableModel.Build(export, timeZone);
        // The spreadsheet gets sortable dates (2026-12-01); the copies for reading get US style.
        List<RList> sortable = ReadableModel.Build(export, timeZone, DateStyle.Sortable);
        DateTime localNow = TimeZoneInfo.ConvertTimeFromUtc(exportedAt.UtcDateTime, timeZone);
        string savedOn = localNow.ToString("ddd, MMM d, yyyy, h:mm tt", CultureInfo.InvariantCulture);

        ReadableHeader HeaderFor(List<RList> shown) => new(
            shown.Count == 1 ? $"{HtmlCopy.ListLabel(shown[0])}: Microsoft To Do list" : "Your Microsoft To Do lists",
            [
                $"Saved by {AppInfo.Name} {AppInfo.Version} on {savedOn}.",
                $"{ReadableModel.Plural(shown.Count, "list")}, {ReadableModel.Plural(shown.Sum(l => l.Count), "task")} ({shown.Sum(l => l.Finished.Count)} finished). Open tasks are shown first, then finished tasks.",
                $"Times are shown in this computer's time zone ({timeZone.Id}). Due and finished dates are shown as days.",
                "This is a copy for reading. The complete data, for other programs, is in export.json.",
            ]);

        void Emit(string relative, string text, bool bom = false)
        {
            byte[] body = Encoding.UTF8.GetBytes(text);
            byte[] bytes = bom ? [.. Encoding.UTF8.GetPreamble(), .. body] : body;
            PrivateFiles.WriteBytes(Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar)), bytes);
            written.Add(relative);
        }

        void EmitAll(string baseName, List<RList> shown, List<RList> shownSortable, string attachmentsPrefix)
        {
            if (copies.HasFlag(ReadableCopies.Html))
            {
                Emit(baseName + ".html", HtmlCopy.Render(shown, HeaderFor(shown), attachmentsPrefix));
            }
            if (copies.HasFlag(ReadableCopies.Csv))
            {
                Emit(baseName + ".csv", CsvCopy.Render(shownSortable), bom: true);
            }
            if (copies.HasFlag(ReadableCopies.Markdown))
            {
                Emit(baseName + ".md", MarkdownCopy.Render(shown, HeaderFor(shown), attachmentsPrefix));
            }
        }

        EmitAll(AllListsName, lists, sortable, "");
        if (lists.Count > 0)
        {
            PrivateFiles.CreateFolder(Path.Combine(folder, PerListFolder));
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lists.Count; i++)
            {
                string name = ReadableModel.ListFileName(i + 1, lists.Count, lists[i].Name);
                while (!usedNames.Add(name))
                {
                    name += "_";
                }
                EmitAll(PerListFolder + "/" + name, [lists[i]], [sortable[i]], "../");
            }
        }
        return written;
    }
}
