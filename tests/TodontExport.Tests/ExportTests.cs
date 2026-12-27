using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using TodontExport.Core;
using TodontExport.Core.Export;
using TodontExport.Core.Graph;

namespace TodontExport.Tests;

/// <summary>A fake Graph that answers by path + query; anything unknown is a 404.</summary>
internal sealed class FakeGraph
{
    public Dictionary<string, Func<HttpResponseMessage>> Routes { get; } = new(StringComparer.Ordinal);

    public FakeHttp Http { get; }

    public FakeGraph() => Http = new FakeHttp((req, _) =>
    {
        string key = Uri.UnescapeDataString(req.RequestUri!.PathAndQuery).Replace("/v1.0/", "", StringComparison.Ordinal);
        return Routes.TryGetValue(key, out var reply)
            ? reply()
            : FakeHttp.Json(HttpStatusCode.NotFound, "{\"error\":{\"code\":\"NotFound\",\"message\":\"no route " + key + "\"}}");
    });

    public void Json(string pathAndQuery, string json) => Routes[pathAndQuery] = () => FakeHttp.Json(HttpStatusCode.OK, json);

    public void Error(string pathAndQuery, HttpStatusCode status) =>
        Routes[pathAndQuery] = () => FakeHttp.Json(status, """{"error":{"code":"Refused","message":"refused by test"}}""");

    public GraphReader Reader() => new(new HttpClient(Http), Test.Endpoints, "tok", _ => Task.FromResult<string?>(null), delay: Test.NoDelay());

    public List<string> Paths => Http.Requests.Select(r => Uri.UnescapeDataString(new Uri(r.Url).PathAndQuery)).ToList();
}

[TestClass]
public sealed class ExportTests
{
    private const string Expand = "$expand=checklistItems,linkedResources";
    private string folder = "";

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void MakeFolder()
    {
        folder = Path.Combine(Path.GetTempPath(), "todont-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
    }

    [TestCleanup]
    public void RemoveFolder() => Directory.Delete(folder, recursive: true);

    private static readonly DateTimeOffset Now = new(2026, 11, 28, 15, 30, 0, TimeSpan.Zero);

    private static List<TodoListInfo> Lists(params string[] json) =>
        json.Select(j => TodoLists.FromJson(JsonNode.Parse(j)!.AsObject())).ToList();

    private static readonly List<TodoListInfo> TwoLists = Lists(
        """{"@odata.etag":"W/1","displayName":"Tasks","isOwner":true,"isShared":false,"wellknownListName":"defaultList","id":"L1"}""",
        """{"@odata.etag":"W/2","displayName":"Groceries 🛒","isOwner":false,"isShared":true,"wellknownListName":"none","id":"L2"}""");

    private async Task<(ExportResult Result, JsonObject Export)> Run(FakeGraph g, List<TodoListInfo> lists, ExportOptions? options = null)
    {
        var result = await new Exporter(g.Reader(), () => Now).ExportAsync(
            lists, options ?? ExportOptions.Defaults, folder, null, null, CancellationToken.None);
        var export = JsonNode.Parse(File.ReadAllText(Path.Combine(result.Folder, "export.json")))!.AsObject();
        return (result, export);
    }

    private static FakeGraph StandardGraph()
    {
        var g = new FakeGraph();
        g.Json($"me/todo/lists/L1/tasks?{Expand}", """
            {"@odata.context":"x","value":[
              {"id":"T1","title":"Buy milk","status":"notStarted","importance":"high","hasAttachments":false,
               "body":{"content":"","contentType":"text"},
               "checklistItems@odata.context":"ctx","checklistItems":[{"displayName":"step 1","isChecked":false,"id":"S1"}]},
              {"id":"T2","title":"Done thing","status":"completed","hasAttachments":true}
            ],"@odata.nextLink":"https://graph.test/v1.0/me/todo/lists/L1/tasks?$expand=checklistItems,linkedResources&$skip=2"}
            """);
        g.Json($"me/todo/lists/L1/tasks?{Expand}&$skip=2", """{"value":[{"id":"T3","title":"Page two","status":"notStarted"}]}""");
        g.Json("me/todo/lists/L1/tasks/T2/attachments", """{"value":[{"id":"A1","name":"photo: 1.jpg","size":3,"contentType":"image/jpeg"}]}""");
        g.Json("me/todo/lists/L1/tasks/T2/attachments/A1", """{"@odata.type":"#microsoft.graph.taskFileAttachment","id":"A1","name":"photo: 1.jpg","size":3,"contentType":"image/jpeg","contentBytes":"AQID"}""");
        g.Json($"me/todo/lists/L2/tasks?{Expand}", """
            {"value":[{"id":"T4","title":"Apples","status":"notStarted",
              "linkedResources":[{"webUrl":"https://example.test","applicationName":"x","id":"R1"}]}]}
            """);
        return g;
    }

    [TestMethod]
    public async Task Exports_lists_tasks_steps_links_and_attachments()
    {
        var (result, export) = await Run(StandardGraph(), TwoLists);

        Assert.AreEqual(Path.Combine(folder, "ms-todo-export-20261128-153000"), result.Folder);
        Assert.IsFalse(Directory.Exists(result.Folder + Exporter.IncompleteSuffix));
        Assert.AreEqual("2026-11-28T15:30:00+00:00", export["exportedAt"]!.ToString());
        Assert.AreEqual("Microsoft Graph v1.0 /me/todo", export["source"]!.ToString());
        CollectionAssert.AreEqual(new[] { "exportedAt", "source", "exporter", "lists", "problems" }, export.Select(kv => kv.Key).ToArray());

        var lists = export["lists"]!.AsArray();
        Assert.HasCount(2, lists);
        // Graph's list fields pass through unchanged, "tasks" is appended.
        CollectionAssert.AreEqual(new[] { "@odata.etag", "displayName", "isOwner", "isShared", "wellknownListName", "id", "tasks" },
            lists[0]!.AsObject().Select(kv => kv.Key).ToArray());
        Assert.AreEqual("Groceries 🛒", lists[1]!["displayName"]!.ToString());

        var tasks = lists[0]!["tasks"]!.AsArray();
        Assert.HasCount(3, tasks); // both pages
        var t1 = tasks[0]!.AsObject();
        Assert.IsFalse(t1.ContainsKey("checklistItems@odata.context"));
        Assert.AreEqual("step 1", t1["checklistItems"]![0]!["displayName"]!.ToString());
        // Missing linkedResources (expanded, none) appended as [], then attachments.
        CollectionAssert.AreEqual(new[] { "id", "title", "status", "importance", "hasAttachments", "body", "checklistItems", "linkedResources", "attachments" },
            t1.Select(kv => kv.Key).ToArray());
        Assert.IsEmpty(t1["linkedResources"]!.AsArray());

        var att = tasks[1]!["attachments"]![0]!.AsObject();
        Assert.IsFalse(att.ContainsKey("contentBytes"));
        string file = att["file"]!.ToString();
        Assert.AreEqual("attachments/" + Exporter.AttachmentPrefix("T2", "A1") + "-photo_ 1.jpg", file);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(result.Folder, file)));

        Assert.AreEqual("R1", lists[1]!["tasks"]![0]!["linkedResources"]![0]!["id"]!.ToString());

        ExportCounts c = result.Counts;
        Assert.AreEqual((2, 4, 1, 1, 1, 1, 0), (c.Lists, c.Tasks, c.Completed, c.Steps, c.Attachments, c.LinkedResources, c.Problems));
    }

    [TestMethod]
    public async Task Meets_the_importer_contract()
    {
        var (_, export) = await Run(StandardGraph(), TwoLists);
        Assert.IsFalse(export.ContainsKey("format"), "never write a top-level format key");
        Assert.IsInstanceOfType<JsonArray>(export["lists"]);
        foreach (JsonNode? list in export["lists"]!.AsArray())
        {
            Assert.IsInstanceOfType<JsonArray>(list!["tasks"], "every list needs a tasks array");
            Assert.IsInstanceOfType<string>(list["displayName"]!.GetValue<string>());
            foreach (JsonNode? task in list["tasks"]!.AsArray())
            {
                Assert.IsInstanceOfType<string>(task!["title"]!.GetValue<string>());
                Assert.IsInstanceOfType<JsonArray>(task["checklistItems"]);
            }
        }
        var exporter = export["exporter"]!.AsObject();
        Assert.AreEqual(AppInfo.Name, exporter["name"]!.ToString());
        Assert.AreEqual("all", exporter["options"]!["lists"]!.ToString());
        Assert.AreEqual("html", exporter["options"]!["readableCopies"]![0]!.ToString());
    }

    [TestMethod]
    public async Task Manifest_has_counts_and_correct_hashes()
    {
        var (result, _) = await Run(StandardGraph(), TwoLists);
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(result.Folder, "manifest.json")))!.AsObject();
        Assert.AreEqual(4, (int)manifest["counts"]!["tasks"]!);
        var hashes = manifest["sha256"]!.AsObject();
        var keys = hashes.Select(kv => kv.Key).ToList();
        CollectionAssert.AreEqual(keys.OrderBy(k => k, StringComparer.Ordinal).ToList(), keys);
        Assert.DoesNotContain("manifest.json", keys);
        // export.json, 1 attachment, the web page with all lists and one per list (2 lists).
        CollectionAssert.AreEquivalent(
            new[] { "export.json", "todo-lists.html", "lists/01 Tasks.html", "lists/02 Groceries.html" },
            keys.Where(k => !k.StartsWith("attachments/", StringComparison.Ordinal)).ToList());
        Assert.HasCount(1, keys.Where(k => k.StartsWith("attachments/", StringComparison.Ordinal)).ToList());
        foreach (var (rel, hash) in hashes)
        {
            Assert.AreEqual(Manifest.HashFile(Path.Combine(result.Folder, rel)), hash!.ToString());
        }
    }

    [TestMethod]
    public async Task Folder_and_files_are_private_on_unix()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Unix permissions only.");
            return;
        }
        var (result, _) = await Run(StandardGraph(), TwoLists);
        var dirMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Assert.AreEqual(dirMode, File.GetUnixFileMode(result.Folder));
        Assert.AreEqual(dirMode, File.GetUnixFileMode(Path.Combine(result.Folder, "attachments")));
        foreach (string f in Directory.EnumerateFiles(result.Folder, "*", SearchOption.AllDirectories))
        {
            Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(f), f);
        }
    }

    [TestMethod]
    public async Task Only_chosen_lists_are_exported()
    {
        var (_, export) = await Run(StandardGraph(), TwoLists, ExportOptions.Defaults with { ListIds = ["L2"] });
        Assert.HasCount(1, export["lists"]!.AsArray());
        Assert.AreEqual("L2", export["lists"]![0]!["id"]!.ToString());
        Assert.AreEqual("L2", export["exporter"]!["options"]!["lists"]![0]!.ToString());
    }

    [TestMethod]
    public async Task Finished_tasks_are_left_out_on_Microsofts_side()
    {
        var g = new FakeGraph();
        g.Json($"me/todo/lists/L1/tasks?{Expand}&$filter=status ne 'completed'", """{"value":[{"id":"T1","title":"Open","status":"notStarted"}]}""");
        var (result, _) = await Run(g, TwoLists.Take(1).ToList(), ExportOptions.Defaults with { IncludeCompleted = false });
        Assert.AreEqual(1, result.Counts.Tasks);
        Assert.AreEqual(0, result.Counts.Problems);
    }

    [TestMethod]
    public async Task Falls_back_to_filtering_locally_when_Microsoft_refuses_the_filter()
    {
        var g = new FakeGraph();
        g.Error($"me/todo/lists/L1/tasks?{Expand}&$filter=status ne 'completed'", HttpStatusCode.BadRequest);
        g.Error("me/todo/lists/L1/tasks?$filter=status ne 'completed'", HttpStatusCode.BadRequest);
        g.Json("me/todo/lists/L1/tasks", """{"value":[{"id":"T1","title":"Open","status":"notStarted"},{"id":"T2","title":"Done","status":"completed"}]}""");
        g.Json("me/todo/lists/L1/tasks/T1/checklistItems", """{"value":[]}""");
        g.Json("me/todo/lists/L1/tasks/T1/linkedResources", """{"value":[]}""");
        var (result, export) = await Run(g, TwoLists.Take(1).ToList(), ExportOptions.Defaults with { IncludeCompleted = false });
        Assert.AreEqual(1, result.Counts.Tasks);
        Assert.AreEqual("T1", export["lists"]![0]!["tasks"]![0]!["id"]!.ToString());
    }

    [TestMethod]
    public async Task Fetches_steps_per_task_when_expand_is_refused()
    {
        var g = new FakeGraph();
        g.Error($"me/todo/lists/L1/tasks?{Expand}", HttpStatusCode.BadRequest);
        g.Json("me/todo/lists/L1/tasks", """{"value":[{"id":"T1","title":"A","status":"notStarted"}]}""");
        g.Json("me/todo/lists/L1/tasks/T1/checklistItems", """{"value":[{"displayName":"s","isChecked":true,"id":"S1"}]}""");
        g.Error("me/todo/lists/L1/tasks/T1/linkedResources", HttpStatusCode.Forbidden);
        var (result, export) = await Run(g, TwoLists.Take(1).ToList());

        var task = export["lists"]![0]!["tasks"]![0]!.AsObject();
        Assert.AreEqual(1, result.Counts.Steps);
        // The failed links fetch is noted on the task and in problems; the export carries on.
        CollectionAssert.AreEqual(new[] { "id", "title", "status", "checklistItems", "linkedResources", "exportProblems", "attachments" },
            task.Select(kv => kv.Key).ToArray());
        Assert.AreEqual(1, result.Counts.Problems);
        StringAssert.StartsWith(export["problems"]![0]!["where"]!.ToString(), "links of \"A\" in \"Tasks\"");
        Assert.AreEqual(403, (int)export["problems"]![0]!["status"]!);
    }

    [TestMethod]
    public async Task A_list_that_fails_halfway_keeps_what_was_read()
    {
        var g = new FakeGraph();
        g.Json($"me/todo/lists/L1/tasks?{Expand}", """{"value":[{"id":"T1","title":"A","status":"notStarted"}],"@odata.nextLink":"https://graph.test/v1.0/me/todo/lists/L1/tasks?$skip=1"}""");
        g.Error("me/todo/lists/L1/tasks?$skip=1", HttpStatusCode.Forbidden);
        var (result, export) = await Run(g, TwoLists.Take(1).ToList());

        var list = export["lists"]![0]!.AsObject();
        Assert.IsTrue((bool)list["exportIncomplete"]!);
        var keys = list.Select(kv => kv.Key).ToList();
        Assert.AreEqual(keys.IndexOf("tasks") - 1, keys.IndexOf("exportIncomplete"));
        Assert.HasCount(1, list["tasks"]!.AsArray());
        Assert.AreEqual(1, result.Counts.Problems);
    }

    [TestMethod]
    public async Task Without_attachments_only_names_and_sizes_are_recorded()
    {
        var g = new FakeGraph();
        g.Json($"me/todo/lists/L1/tasks?{Expand}", """{"value":[{"id":"T1","title":"A","status":"notStarted","hasAttachments":true}]}""");
        g.Json("me/todo/lists/L1/tasks/T1/attachments?$select=id,name,size,contentType,lastModifiedDateTime",
            """{"value":[{"id":"A1","name":"doc.pdf","size":1234,"contentType":"application/pdf"}]}""");
        var (result, export) = await Run(g, TwoLists.Take(1).ToList(), ExportOptions.Defaults with { DownloadAttachments = false });

        var att = export["lists"]![0]!["tasks"]![0]!["attachments"]![0]!.AsObject();
        Assert.AreEqual("doc.pdf", att["name"]!.ToString());
        Assert.IsFalse((bool)att["exporter"]!["downloaded"]!);
        Assert.IsFalse(att.ContainsKey("file"));
        Assert.AreEqual(0, result.Counts.Attachments);
        Assert.IsEmpty(Directory.GetFiles(Path.Combine(result.Folder, "attachments")));
        Assert.IsFalse(g.Paths.Any(p => p.Contains("/attachments/A1", StringComparison.Ordinal)), "file contents must not be downloaded");
    }

    [TestMethod]
    public async Task Attachments_on_shared_lists_that_Microsoft_refuses_are_counted_separately()
    {
        var g = new FakeGraph();
        g.Json("me/todo/lists?$top=1", """{"value":[]}"""); // the sign-in still works
        g.Json($"me/todo/lists/L2/tasks?{Expand}", """{"value":[{"id":"T1","title":"A","status":"notStarted","hasAttachments":true}]}""");
        g.Error("me/todo/lists/L2/tasks/T1/attachments", HttpStatusCode.Unauthorized);
        var (result, export) = await Run(g, TwoLists.Skip(1).ToList());
        Assert.AreEqual(1, result.Counts.Problems);
        Assert.AreEqual(1, result.Counts.SharedListAttachmentsNotAllowed);
        Assert.AreEqual(1, result.Counts.Tasks);
        Assert.IsEmpty(export["lists"]![0]!["tasks"]![0]!["attachments"]!.AsArray());
    }

    [TestMethod]
    [DataRow("photo.jpg", "photo.jpg")]
    [DataRow("my: file?.txt", "my_ file_.txt")]
    [DataRow("..hidden..", "hidden")]
    [DataRow("äöü", "_")]
    [DataRow("   ", "file")]
    [DataRow("", "file")]
    public void Safe_names_match_the_reference(string name, string expected) =>
        Assert.AreEqual(expected, Exporter.SafeName(name));

    [TestMethod]
    public void Safe_names_are_at_most_120_characters() =>
        Assert.AreEqual(120, Exporter.SafeName(new string('a', 300)).Length);

    [TestMethod]
    public async Task Emoji_and_slashes_are_written_as_valid_json()
    {
        var (result, _) = await Run(StandardGraph(), TwoLists);
        string text = File.ReadAllText(Path.Combine(result.Folder, "export.json"), Encoding.UTF8);
        StringAssert.Contains(text, "\"https://example.test\""); // "/" not escaped
        StringAssert.Contains(text, "    \"lists\": ["); // 4-space indent
        Assert.DoesNotContain("\r\n", text);
    }
}
