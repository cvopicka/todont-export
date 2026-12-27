using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TodontExport.Core.Readable;

internal sealed record RList(string Name, bool SharedWithMe, bool FlaggedEmails, bool Incomplete, List<RTask> Open, List<RTask> Finished)
{
    public int Count => Open.Count + Finished.Count;
}

internal sealed record RTask(
    string Title,
    bool Finished,
    bool Important,
    string? Due,
    string? FinishedOn,
    string? Reminder,
    string? Created,
    string? Repeats,
    string Notes,
    List<RStep> Steps,
    List<RLink> Links,
    List<RAttachment> Attachments,
    bool AttachmentsNotRead);

internal sealed record RStep(string Text, bool Done);

/// <summary>How dates are written: US style for reading, or sortable for spreadsheets.</summary>
internal enum DateStyle
{
    /// <summary>"Tue, Dec 1, 2026" and "Sun, Nov 1, 2026, 4:00 AM".</summary>
    Reading,

    /// <summary>"2026-12-01" and "2026-11-01 04:00" (sorts correctly as text).</summary>
    Sortable,
}

/// <param name="Url">Only http, https or mailto; otherwise null (shown as text).</param>
internal sealed record RLink(string Text, string? Url);

/// <param name="File">Path relative to the export folder, when the file was saved.</param>
internal sealed record RAttachment(string Name, string? Size, string? File, string? Note);

/// <summary>
/// Turns export.json into simple display data for the readable copies: dates formatted for
/// people, notes as plain text, open tasks before finished ones (each in Microsoft's order).
/// </summary>
internal static partial class ReadableModel
{
    public static List<RList> Build(JsonObject export, TimeZoneInfo timeZone, DateStyle style = DateStyle.Reading)
    {
        var lists = new List<RList>();
        foreach (JsonObject list in (export["lists"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var tasks = (list["tasks"] as JsonArray ?? []).OfType<JsonObject>().Select(t => Task(t, timeZone, style)).ToList();
            lists.Add(new RList(
                Str(list["displayName"]) is { Length: > 0 } n ? n : "(no name)",
                list["isOwner"] is JsonValue o && o.TryGetValue(out bool owner) && !owner,
                Str(list["wellknownListName"]) == "flaggedEmails",
                list["exportIncomplete"] is JsonValue inc && inc.TryGetValue(out bool incomplete) && incomplete,
                tasks.Where(t => !t.Finished).ToList(),
                tasks.Where(t => t.Finished).ToList()));
        }
        return lists;
    }

    private static RTask Task(JsonObject t, TimeZoneInfo tz, DateStyle style)
    {
        var steps = (t["checklistItems"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(s => new RStep(Str(s["displayName"]) ?? "", s["isChecked"] is JsonValue c && c.TryGetValue(out bool done) && done))
            .ToList();
        var links = (t["linkedResources"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(l => new RLink(
                Str(l["displayName"]) ?? Str(l["applicationName"]) ?? Str(l["webUrl"]) ?? "link",
                SafeUrl(Str(l["webUrl"]))))
            .ToList();
        var attachments = (t["attachments"] as JsonArray ?? []).OfType<JsonObject>().Select(Attachment).ToList();
        bool notRead = (t["exportProblems"] as JsonArray ?? [])
            .Any(p => Str(p)?.StartsWith("attachments:", StringComparison.Ordinal) == true);

        return new RTask(
            Str(t["title"]) is { Length: > 0 } title ? title : "(no title)",
            Str(t["status"]) == "completed",
            Str(t["importance"]) == "high",
            DayOf(t["dueDateTime"], style),
            DayOf(t["completedDateTime"], style),
            t["isReminderOn"] is JsonValue r && r.TryGetValue(out bool on) && on ? LocalTime(t["reminderDateTime"], tz, style) : null,
            LocalTime(t["createdDateTime"], tz, style),
            Repeats(t["recurrence"]),
            Notes(t["body"]),
            steps,
            links,
            attachments,
            notRead);
    }

    private static RAttachment Attachment(JsonObject a)
    {
        string name = Str(a["name"]) ?? "file";
        long? size = a["size"] is JsonValue s && s.TryGetValue(out long bytes) ? bytes : null;
        string? file = Str(a["file"]);
        string? note = null;
        if (file is null)
        {
            note = a["exporter"]?["downloaded"] is JsonValue d && d.TryGetValue(out bool downloaded) && !downloaded
                ? "not saved (you chose not to save attached files)"
                : a.ContainsKey("exportProblem") ? "not saved (Microsoft did not send it)" : "not saved (empty file)";
        }
        return new RAttachment(name, size is null ? null : FormatSize(size.Value), file, note);
    }

    // ---------------------------------------------------------------- formatting

    /// <summary>
    /// Due and finished dates are days in To Do: show the stored day as-is (no time-zone shift,
    /// which could move it to the day before).
    /// </summary>
    internal static string? DayOf(JsonNode? node, DateStyle style = DateStyle.Reading)
    {
        string? text = node is JsonObject o ? Str(o["dateTime"]) : Str(node);
        if (text is null || text.Length < 10 || !DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day))
        {
            return text;
        }
        return day.ToString(style == DateStyle.Sortable ? "yyyy-MM-dd" : "ddd, MMM d, yyyy", CultureInfo.InvariantCulture);
    }

    /// <summary>A real moment in time (created, reminder), shown in the given time zone.</summary>
    internal static string? LocalTime(JsonNode? node, TimeZoneInfo tz, DateStyle style = DateStyle.Reading)
    {
        string? text;
        string? zone = null;
        if (node is JsonObject o)
        {
            text = Str(o["dateTime"]);
            zone = Str(o["timeZone"]);
        }
        else
        {
            text = Str(node);
        }
        if (text is null)
        {
            return null;
        }

        DateTimeOffset moment;
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset) && HasOffset(text))
        {
            moment = withOffset;
        }
        else if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime plain))
        {
            TimeZoneInfo source = TimeZoneInfo.Utc;
            if (zone is not null && !zone.Equals("UTC", StringComparison.OrdinalIgnoreCase)
                && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out TimeZoneInfo? found))
            {
                source = found;
            }
            DateTime unspecified = DateTime.SpecifyKind(plain, DateTimeKind.Unspecified);
            moment = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(unspecified, source), TimeSpan.Zero);
        }
        else
        {
            return text;
        }
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(moment.UtcDateTime, tz);
        return local.ToString(style == DateStyle.Sortable ? "yyyy-MM-dd HH:mm" : "ddd, MMM d, yyyy, h:mm tt", CultureInfo.InvariantCulture);
    }

    private static bool HasOffset(string text) =>
        text.EndsWith('Z') || OffsetSuffix().IsMatch(text);

    [GeneratedRegex(@"[+-]\d{2}:\d{2}$")]
    private static partial Regex OffsetSuffix();

    internal static string? Repeats(JsonNode? recurrence)
    {
        if (recurrence is not JsonObject r || r.Count == 0)
        {
            return recurrence is JsonValue v && v.TryGetValue(out bool b) && b ? "Repeats" : null;
        }
        if (r["pattern"] is not JsonObject p)
        {
            return "Repeats";
        }
        string? unit = Str(p["type"]) switch
        {
            "daily" => "day",
            "weekly" => "week",
            "absoluteMonthly" or "relativeMonthly" => "month",
            "absoluteYearly" or "relativeYearly" => "year",
            _ => null,
        };
        if (unit is null)
        {
            return "Repeats";
        }
        int interval = p["interval"] is JsonValue iv && iv.TryGetValue(out int i) && i > 1 ? i : 1;
        string text = interval == 1 ? $"Repeats every {unit}" : $"Repeats every {interval} {unit}s";
        var days = (p["daysOfWeek"] as JsonArray ?? []).Select(Str).OfType<string>()
            .Select(d => char.ToUpperInvariant(d[0]) + d[1..]).ToList();
        if (unit == "week" && days.Count > 0)
        {
            text += " on " + string.Join(", ", days);
        }
        return text;
    }

    internal static string Notes(JsonNode? body)
    {
        if (body is not JsonObject b || Str(b["content"]) is not string content || content.Length == 0)
        {
            return "";
        }
        string text = Str(b["contentType"])?.Equals("html", StringComparison.OrdinalIgnoreCase) == true ? HtmlToText(content) : content;
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        text = string.Join('\n', text.Split('\n').Select(l => l.TrimEnd()));
        return ManyBlankLines().Replace(text, "\n\n").Trim();
    }

    /// <summary>Plain text from Microsoft's HTML notes. Scripts and styles are dropped, never run.</summary>
    internal static string HtmlToText(string html)
    {
        string s = ScriptOrStyle().Replace(html, "");
        s = LineBreak().Replace(s, "\n");
        s = BlockEnd().Replace(s, "\n");
        s = ListItem().Replace(s, "\n• ");
        s = AnyTag().Replace(s, "");
        return WebUtility.HtmlDecode(s).Replace(' ', ' ');
    }

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"</(p|div|tr|h[1-6]|ul|ol|table)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnd();

    [GeneratedRegex(@"<li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex ListItem();

    [GeneratedRegex(@"<[^>]*>", RegexOptions.Singleline)]
    private static partial Regex AnyTag();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex ManyBlankLines();

    internal static string? SafeUrl(string? url) =>
        url is not null && Uri.TryCreate(url, UriKind.Absolute, out Uri? u) && (u.Scheme is "http" or "https" or "mailto") ? url : null;

    internal static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB".Replace(',', '.'),
        _ => $"{bytes / (1024.0 * 1024):0.#} MB".Replace(',', '.'),
    };

    internal static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    /// <summary>A friendly, safe file name for a list's own copy, e.g. "08 Groceries".</summary>
    internal static string ListFileName(int number, int count, string listName)
    {
        string cleaned = NotFileFriendly().Replace(listName, " ");
        cleaned = Spaces().Replace(cleaned, " ").Trim(' ', '.', '_', '-');
        if (cleaned.Length == 0)
        {
            cleaned = "list";
        }
        if (cleaned.Length > 60)
        {
            cleaned = cleaned[..60].TrimEnd(' ', '.', '_', '-');
        }
        string digits = number.ToString(CultureInfo.InvariantCulture).PadLeft(count.ToString(CultureInfo.InvariantCulture).Length < 2 ? 2 : count.ToString(CultureInfo.InvariantCulture).Length, '0');
        return digits + " " + cleaned;
    }

    [GeneratedRegex("[^A-Za-z0-9 ._-]+")]
    private static partial Regex NotFileFriendly();

    [GeneratedRegex(" {2,}")]
    private static partial Regex Spaces();

    internal static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    internal static string Join(IEnumerable<string?> parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

    internal static StringBuilder AppendLineLf(this StringBuilder sb, string line = "") => sb.Append(line).Append('\n');
}
