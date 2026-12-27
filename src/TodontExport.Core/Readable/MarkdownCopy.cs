using System.Text;
using System.Text.RegularExpressions;

namespace TodontExport.Core.Readable;

/// <summary>The plain-text copy (Markdown): readable as-is in any text editor.</summary>
internal static partial class MarkdownCopy
{
    public static string Render(List<RList> lists, ReadableHeader header, string attachmentsPrefix)
    {
        var sb = new StringBuilder();
        sb.AppendLineLf("# " + Escape(header.Title));
        sb.AppendLineLf();
        foreach (string line in header.Lines)
        {
            sb.AppendLineLf(Escape(line) + "  ");
        }
        foreach (RList list in lists)
        {
            sb.AppendLineLf();
            sb.AppendLineLf($"## {Escape(HtmlCopy.ListLabel(list))}");
            sb.AppendLineLf();
            sb.AppendLineLf($"{ReadableModel.Plural(list.Open.Count, "open task")}, {list.Finished.Count} finished.");
            if (list.Incomplete)
            {
                sb.AppendLineLf();
                sb.AppendLineLf("**Part of this list could not be read from Microsoft, so it may be incomplete.**");
            }
            Section(sb, $"Open ({list.Open.Count})", list.Open, attachmentsPrefix);
            Section(sb, $"Finished ({list.Finished.Count})", list.Finished, attachmentsPrefix);
        }
        return sb.ToString();
    }

    private static void Section(StringBuilder sb, string heading, List<RTask> tasks, string attachmentsPrefix)
    {
        if (tasks.Count == 0)
        {
            return;
        }
        sb.AppendLineLf();
        sb.AppendLineLf("### " + heading);
        sb.AppendLineLf();
        foreach (RTask t in tasks)
        {
            string meta = ReadableModel.Join([
                t.Important ? "important" : null,
                t.Due is null ? null : "due " + t.Due,
                t.FinishedOn is null ? null : "finished " + t.FinishedOn,
                t.Repeats?.ToLowerInvariant(),
                t.Reminder is null ? null : "reminder " + t.Reminder,
            ]);
            sb.AppendLineLf($"- [{(t.Finished ? "x" : " ")}] {Escape(t.Title)}{(meta.Length > 0 ? " (" + Escape(meta) + ")" : "")}");
            foreach (string line in t.Notes.Split('\n', StringSplitOptions.None).Where(_ => t.Notes.Length > 0))
            {
                sb.AppendLineLf("      " + (line.Length == 0 ? "" : "> " + Escape(line)));
            }
            foreach (RStep s in t.Steps)
            {
                sb.AppendLineLf($"    - [{(s.Done ? "x" : " ")}] {Escape(s.Text)}");
            }
            foreach (RLink l in t.Links)
            {
                sb.AppendLineLf($"    - Link: {Escape(l.Text)}{(l.Url is null ? "" : " <" + l.Url + ">")}");
            }
            foreach (RAttachment a in t.Attachments)
            {
                string size = a.Size is null ? "" : $" ({a.Size})";
                sb.AppendLineLf(a.File is null
                    ? $"    - Attached file: {Escape(a.Name)}{size}, {a.Note ?? "not saved"}"
                    : $"    - Attached file: [{Escape(a.Name)}](<{attachmentsPrefix}{a.File}>){size}");
            }
            if (t.AttachmentsNotRead)
            {
                sb.AppendLineLf("    - Attached files that Microsoft did not let this program read: open the task in Microsoft To Do to see them.");
            }
        }
    }

    /// <summary>Backslash-escapes characters that would change the text's meaning in Markdown.</summary>
    internal static string Escape(string s) => Special().Replace(s, @"\$0");

    [GeneratedRegex(@"[\\`*_\[\]<>#|]")]
    private static partial Regex Special();
}
