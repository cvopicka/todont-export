using System.Text;
using System.Text.Json.Nodes;
using TodontExport.Core;
using TodontExport.Core.Readable;

namespace TodontExport.Tests;

[TestClass]
public sealed class ReadableTests
{
    private string folder = "";

    [TestInitialize]
    public void MakeFolder()
    {
        folder = Path.Combine(Path.GetTempPath(), "todont-readable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
    }

    [TestCleanup]
    public void RemoveFolder() => Directory.Delete(folder, recursive: true);

    /// <summary>A fixed time zone 6 hours behind UTC, so tests do not depend on this computer.</summary>
    private static readonly TimeZoneInfo Central = TimeZoneInfo.CreateCustomTimeZone("Test/Central", TimeSpan.FromHours(-6), "Test Central", "Test Central");

    private static readonly DateTimeOffset Saved = new(2026, 11, 28, 18, 0, 0, TimeSpan.Zero);

    private static JsonObject Export() => JsonNode.Parse("""
        {"exportedAt":"2026-11-28T18:00:00+00:00","lists":[
          {"displayName":"Tasks","isOwner":true,"wellknownListName":"defaultList","id":"L1","tasks":[
            {"id":"T1","title":"Done <b>thing</b>","status":"completed","importance":"normal",
             "completedDateTime":{"dateTime":"2026-11-05T00:00:00.0000000","timeZone":"UTC"},"checklistItems":[],"linkedResources":[],"attachments":[]},
            {"id":"T2","title":"=HYPERLINK(\"http://evil\")","status":"notStarted","importance":"high",
             "createdDateTime":"2026-11-01T10:00:00Z",
             "dueDateTime":{"dateTime":"2026-12-01T00:00:00.0000000","timeZone":"UTC"},
             "isReminderOn":true,"reminderDateTime":{"dateTime":"2026-11-30T15:00:00.0000000","timeZone":"UTC"},
             "recurrence":{"pattern":{"type":"weekly","interval":2,"daysOfWeek":["monday","friday"]}},
             "body":{"contentType":"html","content":"<p>Line one &amp; more</p><script>alert(1)</script><ul><li>a</li><li>b</li></ul>"},
             "checklistItems":[{"displayName":"step *one*","isChecked":true},{"displayName":"step two","isChecked":false}],
             "linkedResources":[{"displayName":"Mail","webUrl":"https://outlook.live.com/x"},{"displayName":"Bad","webUrl":"javascript:alert(1)"}],
             "attachments":[{"id":"A1","name":"photo 1.jpg","size":2048,"file":"attachments/0123456789abcdef-photo 1.jpg"},
                            {"id":"A2","name":"skipped.pdf","size":10,"exporter":{"downloaded":false}}]}]},
          {"displayName":"🛒 Groceries / Market","isOwner":false,"isShared":true,"id":"L2","exportIncomplete":true,"tasks":[
            {"id":"T3","title":"Apples","status":"notStarted","hasAttachments":true,"exportProblems":["attachments: 401 accessDenied"],
             "checklistItems":[],"linkedResources":[],"attachments":[]}]}
        ],"problems":[]}
        """)!.AsObject();

    private IReadOnlyList<string> WriteAll() =>
        ReadableCopyWriter.Write(folder, Export(), ReadableCopies.Html | ReadableCopies.Csv | ReadableCopies.Markdown, Central, Saved);

    private string Read(string relative) => File.ReadAllText(Path.Combine(folder, relative), Encoding.UTF8);

    [TestMethod]
    public void Writes_one_file_per_format_plus_one_per_list()
    {
        var files = WriteAll();
        CollectionAssert.AreEquivalent(new[]
        {
            "todo-lists.html", "todo-lists.csv", "todo-lists.md",
            "lists/01 Tasks.html", "lists/01 Tasks.csv", "lists/01 Tasks.md",
            "lists/02 Groceries Market.html", "lists/02 Groceries Market.csv", "lists/02 Groceries Market.md",
        }, files.ToList());
        foreach (string f in files)
        {
            Assert.IsTrue(File.Exists(Path.Combine(folder, f)), f);
        }
    }

    [TestMethod]
    public void Html_is_inert_and_escaped()
    {
        WriteAll();
        string html = Read("todo-lists.html");
        StringAssert.Contains(html, "Content-Security-Policy");
        StringAssert.Contains(html, "default-src 'none'");
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("alert(1)", html, "script content in notes must be dropped, and javascript: links not linked");
        StringAssert.Contains(html, "Done &lt;b&gt;thing&lt;/b&gt;");
        StringAssert.Contains(html, "<li>Link: Bad</li>");
        StringAssert.Contains(html, "href=\"https://outlook.live.com/x\" rel=\"noopener noreferrer\"");
    }

    [TestMethod]
    public void Html_shows_open_tasks_first_and_folds_finished_ones()
    {
        WriteAll();
        string html = Read("todo-lists.html");
        int open = html.IndexOf("HYPERLINK", StringComparison.Ordinal);
        int details = html.IndexOf("<details><summary>Finished (1)", StringComparison.Ordinal);
        int done = html.IndexOf("Done &lt;b&gt;", StringComparison.Ordinal);
        Assert.IsTrue(open < details && details < done, "open first, then folded finished tasks");
        StringAssert.Contains(html, "Groceries / Market (shared with you)");
        StringAssert.Contains(html, "may be incomplete");
        StringAssert.Contains(html, "did not let this program read");
    }

    [TestMethod]
    public void Dates_and_details_are_written_for_people()
    {
        WriteAll();
        string html = Read("todo-lists.html");
        StringAssert.Contains(html, "Due Tue, Dec 1, 2026"); // a day, not shifted by the time zone
        StringAssert.Contains(html, "Finished Thu, Nov 5, 2026");
        StringAssert.Contains(html, "Created Sun, Nov 1, 2026, 4:00 AM"); // 10:00 UTC in UTC-6
        StringAssert.Contains(html, "Reminder Mon, Nov 30, 2026, 9:00 AM");
        StringAssert.Contains(html, "Repeats every 2 weeks on Monday, Friday");
        StringAssert.Contains(html, "★ Important");
        StringAssert.Contains(html, "Line one &amp; more");
        StringAssert.Contains(html, "• a");
        StringAssert.Contains(html, "time zone (Test/Central)");
        StringAssert.Contains(html, "Saved by ToDon&#39;t Export");
    }

    [TestMethod]
    public void Attachments_link_to_the_saved_files()
    {
        WriteAll();
        StringAssert.Contains(Read("todo-lists.html"), "href=\"attachments/0123456789abcdef-photo%201.jpg\"");
        StringAssert.Contains(Read("lists/01 Tasks.html"), "href=\"../attachments/0123456789abcdef-photo%201.jpg\"");
        StringAssert.Contains(Read("todo-lists.html"), "skipped.pdf (10 bytes), not saved (you chose not to save attached files)");
        StringAssert.Contains(Read("todo-lists.html"), "photo 1.jpg</a> (2 KB)");
    }

    [TestMethod]
    public void Csv_has_a_bom_and_defuses_formulas()
    {
        WriteAll();
        byte[] bytes = File.ReadAllBytes(Path.Combine(folder, "todo-lists.csv"));
        CollectionAssert.AreEqual(Encoding.UTF8.GetPreamble(), bytes.Take(3).ToArray());
        string csv = Read("todo-lists.csv");
        StringAssert.StartsWith(csv.TrimStart('﻿'), "\"List\",\"Shared with you\",\"Title\"");
        StringAssert.Contains(csv, "\"'=HYPERLINK(\"\"http://evil\"\")\"");
        StringAssert.Contains(csv, "\"[x] step *one*\n[ ] step two\"");
        StringAssert.Contains(csv, "\"🛒 Groceries / Market\",\"yes\",\"Apples\",\"Open\"");
        // Sortable dates in the spreadsheet: due, finished, reminder and created.
        StringAssert.Contains(csv, "\"Open\",\"2026-12-01\",\"\"");
        StringAssert.Contains(csv, "\"Finished\",\"\",\"2026-11-05\"");
        StringAssert.Contains(csv, "\"2026-11-30 09:00\",\"2026-11-01 04:00\"");
        Assert.DoesNotContain("Dec 1, 2026", csv);
    }

    [TestMethod]
    [DataRow("=1+1", "\"'=1+1\"")]
    [DataRow("+1", "\"'+1\"")]
    [DataRow("-1", "\"'-1\"")]
    [DataRow("@x", "\"'@x\"")]
    [DataRow("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [DataRow("plain", "\"plain\"")]
    public void Csv_fields(string value, string expected) => Assert.AreEqual(expected, CsvCopy.Field(value));

    [TestMethod]
    public void Markdown_is_escaped_and_ordered()
    {
        WriteAll();
        string md = Read("todo-lists.md");
        StringAssert.Contains(md, "# Your Microsoft To Do lists");
        StringAssert.Contains(md, "- [x] Done \\<b\\>thing\\</b\\>");
        StringAssert.Contains(md, "    - [x] step \\*one\\*");
        StringAssert.Contains(md, "## 🛒 Groceries / Market (shared with you)");
        Assert.IsLessThan(md.IndexOf("### Finished", StringComparison.Ordinal), md.IndexOf("### Open", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(1, 11, "Tasks", "01 Tasks")]
    [DataRow(8, 11, "🏗Groceries", "08 Groceries")]
    [DataRow(3, 5, "a/b:c", "03 a b c")]
    [DataRow(2, 3, "🛒", "02 list")]
    [DataRow(12, 120, "x", "012 x")]
    public void List_file_names_are_friendly(int number, int count, string name, string expected) =>
        Assert.AreEqual(expected, ReadableModel.ListFileName(number, count, name));

    [TestMethod]
    public void No_copies_chosen_writes_nothing()
    {
        Assert.IsEmpty(ReadableCopyWriter.Write(folder, Export(), ReadableCopies.None, Central, Saved));
        Assert.IsEmpty(Directory.GetFileSystemEntries(folder));
    }
}
