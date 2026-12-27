using System.Text;

namespace TodontExport.Core.Readable;

/// <summary>
/// The spreadsheet copy: one row per task (open tasks first in each list). Every field is quoted,
/// and fields that a spreadsheet would treat as a formula are made harmless.
/// </summary>
internal static class CsvCopy
{
    private static readonly string[] Columns =
    [
        "List", "Shared with you", "Title", "Status", "Due", "Finished on", "Important", "Repeats",
        "Steps", "Notes", "Attached files", "Links", "Reminder", "Created",
    ];

    public static string Render(List<RList> lists)
    {
        var sb = new StringBuilder();
        Row(sb, Columns);
        foreach (RList list in lists)
        {
            foreach (RTask t in list.Open.Concat(list.Finished))
            {
                Row(sb,
                [
                    list.Name,
                    list.SharedWithMe ? "yes" : "no",
                    t.Title,
                    t.Finished ? "Finished" : "Open",
                    t.Due ?? "",
                    t.FinishedOn ?? "",
                    t.Important ? "yes" : "no",
                    t.Repeats ?? "",
                    string.Join("\n", t.Steps.Select(s => (s.Done ? "[x] " : "[ ] ") + s.Text)),
                    t.Notes,
                    string.Join("\n", t.Attachments.Select(a => a.Name + (a.File is null ? " (" + (a.Note ?? "not saved") + ")" : "")))
                        + (t.AttachmentsNotRead ? (t.Attachments.Count > 0 ? "\n" : "") + "(attached files Microsoft did not let this program read)" : ""),
                    string.Join("\n", t.Links.Select(l => l.Url is null ? l.Text : l.Text + " " + l.Url)),
                    t.Reminder ?? "",
                    t.Created ?? "",
                ]);
            }
        }
        return sb.ToString();
    }

    private static void Row(StringBuilder sb, IEnumerable<string> fields)
    {
        sb.Append(string.Join(',', fields.Select(Field)));
        sb.Append("\r\n");
    }

    internal static string Field(string value)
    {
        // A cell starting with = + - @ (or a tab/CR) could run as a formula in a spreadsheet.
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
