using System.Net;
using System.Text;

namespace TodontExport.Core.Readable;

/// <summary>
/// The web-page copy: one self-contained, inert HTML file (no scripts, nothing loaded from the
/// internet; a Content-Security-Policy enforces that), laid out for reading and printing.
/// </summary>
internal static class HtmlCopy
{
    private const string Style = """
        :root { color-scheme: light; }
        body { font-family: system-ui, -apple-system, "Segoe UI", Roboto, sans-serif; color: #1d2125; background: #fff;
               max-width: 52rem; margin: 0 auto; padding: 1.5rem 1rem 4rem; line-height: 1.45; }
        h1 { font-size: 1.7rem; margin-bottom: .2rem; }
        h2 { font-size: 1.35rem; margin-top: 2.5rem; padding-bottom: .3rem; border-bottom: 2px solid #d0d7de; }
        h3 { font-size: 1.05rem; margin: 1.2rem 0 .4rem; }
        .about { color: #444; background: #f4f6f8; border-radius: 8px; padding: .8rem 1rem; }
        .about p { margin: .3rem 0; }
        nav ol { columns: 2; padding-left: 1.4rem; }
        .count { color: #555; font-weight: normal; font-size: .95rem; }
        .warn { color: #8a4b00; }
        .task { border: 1px solid #d0d7de; border-radius: 8px; padding: .55rem .8rem; margin: .5rem 0; break-inside: avoid; }
        .task.done { background: #f6f8fa; }
        .title { font-weight: 600; }
        .done .title { text-decoration: line-through; color: #555; }
        .meta { color: #555; font-size: .9rem; }
        .important { color: #b00020; font-weight: 600; }
        .notes { white-space: pre-wrap; margin: .4rem 0; }
        ul.steps, ul.files, ul.links { margin: .3rem 0; padding-left: 1.3rem; }
        ul.steps { list-style: none; padding-left: .2rem; }
        details > summary { cursor: pointer; font-weight: 600; margin: 1rem 0 .4rem; }
        @media print { body { max-width: none; padding: 0; } nav, .noprint { display: none; } h2 { break-before: page; } }
        """;

    /// <param name="attachmentsPrefix">"" for the main file, "../" for files in the lists folder.</param>
    public static string Render(List<RList> lists, ReadableHeader header, string attachmentsPrefix)
    {
        var sb = new StringBuilder();
        sb.AppendLineLf("<!doctype html>");
        sb.AppendLineLf("<html lang=\"en\">");
        sb.AppendLineLf("<head>");
        sb.AppendLineLf("<meta charset=\"utf-8\">");
        sb.AppendLineLf("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        // Nothing may load or run: no scripts, no remote images, fonts or styles.
        sb.AppendLineLf("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'; img-src 'none'; form-action 'none'; base-uri 'none'\">");
        sb.AppendLineLf("<meta name=\"referrer\" content=\"no-referrer\">");
        sb.AppendLineLf($"<title>{H(header.Title)}</title>");
        sb.AppendLineLf($"<style>{Style}</style>");
        sb.AppendLineLf("</head>");
        sb.AppendLineLf("<body>");
        sb.AppendLineLf($"<h1>{H(header.Title)}</h1>");
        sb.AppendLineLf("<div class=\"about\">");
        foreach (string line in header.Lines)
        {
            sb.AppendLineLf($"<p>{H(line)}</p>");
        }
        sb.AppendLineLf("<p class=\"noprint\">Finished tasks are folded away under \"Finished\". Click it to see them. To print or save them as a PDF too, open each \"Finished\" part first, then choose Print.</p>");
        sb.AppendLineLf("</div>");

        if (lists.Count > 1)
        {
            sb.AppendLineLf("<nav><h3>Lists</h3><ol>");
            for (int i = 0; i < lists.Count; i++)
            {
                sb.AppendLineLf($"<li><a href=\"#list-{i + 1}\">{H(ListLabel(lists[i]))}</a> <span class=\"count\">({ReadableModel.Plural(lists[i].Count, "task")})</span></li>");
            }
            sb.AppendLineLf("</ol></nav>");
        }

        for (int i = 0; i < lists.Count; i++)
        {
            RList list = lists[i];
            sb.AppendLineLf($"<h2 id=\"list-{i + 1}\">{H(ListLabel(list))} <span class=\"count\">{ReadableModel.Plural(list.Open.Count, "open task")}, {list.Finished.Count} finished</span></h2>");
            if (list.Incomplete)
            {
                sb.AppendLineLf("<p class=\"warn\">Part of this list could not be read from Microsoft, so it may be incomplete.</p>");
            }
            if (list.Count == 0)
            {
                sb.AppendLineLf("<p class=\"meta\">This list has no tasks.</p>");
                continue;
            }
            sb.AppendLineLf($"<h3>Open ({list.Open.Count})</h3>");
            if (list.Open.Count == 0)
            {
                sb.AppendLineLf("<p class=\"meta\">No open tasks.</p>");
            }
            foreach (RTask task in list.Open)
            {
                Task(sb, task, attachmentsPrefix);
            }
            if (list.Finished.Count > 0)
            {
                sb.AppendLineLf($"<details><summary>Finished ({list.Finished.Count}) - click to show</summary>");
                foreach (RTask task in list.Finished)
                {
                    Task(sb, task, attachmentsPrefix);
                }
                sb.AppendLineLf("</details>");
            }
        }
        sb.AppendLineLf("</body>");
        sb.AppendLineLf("</html>");
        return sb.ToString();
    }

    private static void Task(StringBuilder sb, RTask t, string attachmentsPrefix)
    {
        sb.AppendLineLf(t.Finished ? "<div class=\"task done\">" : "<div class=\"task\">");
        sb.Append($"<div><span class=\"title\">{(t.Finished ? "✔ " : "")}{H(t.Title)}</span>");
        if (t.Important)
        {
            sb.Append(" <span class=\"important\">★ Important</span>");
        }
        sb.AppendLineLf("</div>");
        string meta = ReadableModel.Join([
            t.Due is null ? null : "Due " + t.Due,
            t.FinishedOn is null ? null : "Finished " + t.FinishedOn,
            t.Repeats,
            t.Reminder is null ? null : "Reminder " + t.Reminder,
            t.Created is null ? null : "Created " + t.Created,
        ]);
        if (meta.Length > 0)
        {
            sb.AppendLineLf($"<div class=\"meta\">{H(meta)}</div>");
        }
        if (t.Notes.Length > 0)
        {
            sb.AppendLineLf($"<div class=\"notes\">{H(t.Notes)}</div>");
        }
        if (t.Steps.Count > 0)
        {
            sb.AppendLineLf("<ul class=\"steps\">");
            foreach (RStep s in t.Steps)
            {
                sb.AppendLineLf($"<li>{(s.Done ? "☑" : "☐")} {H(s.Text)}</li>");
            }
            sb.AppendLineLf("</ul>");
        }
        if (t.Links.Count > 0)
        {
            sb.AppendLineLf("<ul class=\"links\">");
            foreach (RLink l in t.Links)
            {
                sb.AppendLineLf(l.Url is null
                    ? $"<li>Link: {H(l.Text)}</li>"
                    : $"<li>Link: <a href=\"{H(l.Url)}\" rel=\"noopener noreferrer\">{H(l.Text)}</a></li>");
            }
            sb.AppendLineLf("</ul>");
        }
        if (t.Attachments.Count > 0)
        {
            sb.AppendLineLf("<ul class=\"files\">");
            foreach (RAttachment a in t.Attachments)
            {
                string size = a.Size is null ? "" : $" ({H(a.Size)})";
                sb.AppendLineLf(a.File is null
                    ? $"<li>Attached file: {H(a.Name)}{size}, {H(a.Note ?? "not saved")}</li>"
                    : $"<li>Attached file: <a href=\"{H(attachmentsPrefix + EscapePath(a.File))}\">{H(a.Name)}</a>{size}</li>");
            }
            sb.AppendLineLf("</ul>");
        }
        if (t.AttachmentsNotRead)
        {
            sb.AppendLineLf("<div class=\"warn\">This task has attached files that Microsoft did not let this program read (for example on a list someone else shared). Open the task in Microsoft To Do to see them.</div>");
        }
        sb.AppendLineLf("</div>");
    }

    internal static string ListLabel(RList list) =>
        list.Name + (list.SharedWithMe ? " (shared with you)" : list.FlaggedEmails ? " (emails you flagged in Outlook)" : "");

    private static string EscapePath(string relative) =>
        string.Join('/', relative.Split('/').Select(Uri.EscapeDataString));

    private static string H(string s) => WebUtility.HtmlEncode(s);
}
