using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using TodontExport.Core;
using TodontExport.Core.Export;
using TodontExport.Core.Graph;

namespace TodontExport.Tests;

/// <summary>
/// Runs the reference PHP exporter and our exporter against the same local fake Microsoft and
/// checks that export.json holds the same data. Needs PHP and the (gitignored, local-only)
/// reference/ folder; skipped when either is missing (e.g. in CI).
/// </summary>
[TestClass]
public sealed class GoldenTests
{
    private const string ClientId = ServiceEndpoints.ClientId;

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public async Task Same_export_as_the_reference_php_script()
    {
        string? script = FindReferenceScript();
        if (script is null || !HasPhp())
        {
            Assert.Inconclusive("Needs php and reference/ms-todo-export.php (local only).");
            return;
        }

        using var server = new FakeMicrosoftServer(Routes());
        string work = Path.Combine(Path.GetTempPath(), "todont-golden-" + Guid.NewGuid().ToString("N"));
        try
        {
            // 1. The reference script.
            var start = new ProcessStartInfo("php") { RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(script);
            start.ArgumentList.Add("--client-id=" + ClientId);
            start.ArgumentList.Add("--out=" + Path.Combine(work, "php"));
            start.Environment["MSTODO_LOGIN_BASE"] = server.Base + "/login";
            start.Environment["MSTODO_GRAPH_BASE"] = server.Base + "/graph";
            using Process php = Process.Start(start)!;
            Task<string> phpOut = php.StandardOutput.ReadToEndAsync();
            Task<string> phpErr = php.StandardError.ReadToEndAsync();
            await php.WaitForExitAsync();
            Assert.AreEqual(0, php.ExitCode, await phpOut + await phpErr);
            string phpFolder = Directory.GetDirectories(Path.Combine(work, "php")).Single();

            // 2. Ours, all options on.
            var endpoints = new ServiceEndpoints(server.Base + "/login", server.Base + "/graph");
            using var http = new HttpClient();
            var graph = new GraphReader(http, endpoints, "t", _ => Task.FromResult<string?>(null));
            var lists = await TodoLists.ReadAllAsync(graph, CancellationToken.None);
            Directory.CreateDirectory(Path.Combine(work, "ours"));
            ExportResult ours = await new Exporter(graph).ExportAsync(
                lists, ExportOptions.Defaults with { Copies = ReadableCopies.None }, Path.Combine(work, "ours"), null, null, CancellationToken.None);

            // 3. Compare export.json as data.
            JsonNode phpExport = Normalize(Load(Path.Combine(phpFolder, "export.json")));
            JsonNode ourExport = Normalize(Load(Path.Combine(ours.Folder, "export.json")));
            string? difference = FirstDifference(phpExport, ourExport, "$");
            Assert.IsNull(difference, difference);

            // 4. Same counts and the same attachment files.
            var phpManifest = Load(Path.Combine(phpFolder, "manifest.json"));
            var ourManifest = Load(Path.Combine(ours.Folder, "manifest.json"));
            Assert.IsTrue(JsonNode.DeepEquals(phpManifest["counts"], ourManifest["counts"]),
                $"counts differ: php {phpManifest["counts"]} ours {ourManifest["counts"]}");
            var phpFiles = phpManifest["sha256"]!.AsObject().Where(kv => kv.Key != "export.json").Select(kv => kv.Key + "=" + kv.Value).ToList();
            var ourFiles = ourManifest["sha256"]!.AsObject().Where(kv => kv.Key != "export.json").Select(kv => kv.Key + "=" + kv.Value).ToList();
            CollectionAssert.AreEqual(phpFiles, ourFiles);
            Assert.IsNotEmpty(ourFiles, "the test data should include an attachment");
        }
        finally
        {
            if (Directory.Exists(work))
            {
                Directory.Delete(work, recursive: true);
            }
        }
    }

    /// <summary>Test data covering the interesting cases. Keys are "METHOD path?query" (decoded).</summary>
    private static Dictionary<string, string> Routes()
    {
        const string expand = "$expand=checklistItems,linkedResources";
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["POST /login/oauth2/v2.0/devicecode"] = """{"device_code":"d","user_code":"U","verification_uri":"http://localhost/x","expires_in":60,"interval":1}""",
            ["POST /login/oauth2/v2.0/token"] = """{"access_token":"t","refresh_token":"r"}""",
            ["GET /graph/me/todo/lists"] = """
                {"@odata.context":"c","value":[
                  {"@odata.etag":"W/\"1\"","displayName":"Tasks","isOwner":true,"isShared":false,"wellknownListName":"defaultList","id":"L1"},
                  {"@odata.etag":"W/\"2\"","displayName":"🏕️ Camping / Ünïcödé","isOwner":false,"isShared":true,"wellknownListName":"none","id":"L2"}]}
                """,
            ["GET /graph/me/todo/lists/L1/tasks?" + expand] = """
                {"value":[
                  {"@odata.etag":"e1","importance":"high","isReminderOn":false,"status":"notStarted","title":"Buy milk & bread <now>",
                   "createdDateTime":"2026-11-01T10:00:00.1234567Z","lastModifiedDateTime":"2026-11-02T10:00:00Z","hasAttachments":false,
                   "categories":[],"id":"T1","body":{"content":"<p>Notes / with \"quotes\"</p>","contentType":"html"},
                   "dueDateTime":{"dateTime":"2026-12-01T00:00:00.0000000","timeZone":"UTC"},
                   "recurrence":{"pattern":{"type":"weekly","interval":1,"daysOfWeek":["monday"]},"range":{"type":"noEnd","startDate":"2026-11-03"}},
                   "checklistItems@odata.context":"ctx",
                   "checklistItems":[{"displayName":"step one","createdDateTime":"2026-11-01T10:00:00Z","isChecked":true,"checkedDateTime":"2026-11-01T11:00:00Z","id":"S1"}]},
                  {"@odata.etag":"e2","importance":"normal","status":"completed","title":"Done with a photo","hasAttachments":true,
                   "completedDateTime":{"dateTime":"2026-11-05T00:00:00.0000000","timeZone":"UTC"},"id":"T2","body":{"content":"","contentType":"text"}}
                ],"@odata.nextLink":"BASE/graph/me/todo/lists/L1/tasks?$expand=checklistItems,linkedResources&$skip=2"}
                """,
            ["GET /graph/me/todo/lists/L1/tasks?" + expand + "&$skip=2"] = """
                {"value":[{"@odata.etag":"e3","status":"notStarted","title":"Page two","id":"T3","body":{"content":"","contentType":"text"},"extensions":{}}]}
                """,
            ["GET /graph/me/todo/lists/L1/tasks/T2/attachments"] = """
                {"value":[{"@odata.type":"#microsoft.graph.taskFileAttachment","id":"A1","name":"my photo?.jpg","size":4,"contentType":"image/jpeg"}]}
                """,
            ["GET /graph/me/todo/lists/L1/tasks/T2/attachments/A1"] = """
                {"@odata.context":"c","@odata.type":"#microsoft.graph.taskFileAttachment","id":"A1","name":"my photo?.jpg","size":4,"contentType":"image/jpeg","lastModifiedDateTime":"2026-11-05T00:00:00Z","contentBytes":"3q2+7w=="}
                """,
            ["GET /graph/me/todo/lists/L2/tasks?" + expand] = """
                {"value":[{"@odata.etag":"e4","status":"notStarted","title":"Tent","id":"T4","body":{"content":"","contentType":"text"},
                  "linkedResources@odata.context":"ctx",
                  "linkedResources":[{"webUrl":"https://outlook.live.com/mail/x","applicationName":"Outlook","displayName":"Mail","id":"R1"}]}]}
                """,
            // The reference fetches steps/links per task when $expand left them out (none exist).
            ["GET /graph/me/todo/lists/L1/tasks/T1/linkedResources"] = """{"value":[]}""",
            ["GET /graph/me/todo/lists/L1/tasks/T2/checklistItems"] = """{"value":[]}""",
            ["GET /graph/me/todo/lists/L1/tasks/T2/linkedResources"] = """{"value":[]}""",
            ["GET /graph/me/todo/lists/L1/tasks/T3/checklistItems"] = """{"value":[]}""",
            ["GET /graph/me/todo/lists/L1/tasks/T3/linkedResources"] = """{"value":[]}""",
            ["GET /graph/me/todo/lists/L2/tasks/T4/checklistItems"] = """{"value":[]}""",
        };
    }

    /// <summary>Drops what is allowed to differ: our "exporter" block, timestamps, {} vs [].</summary>
    private static JsonNode Normalize(JsonNode node)
    {
        if (node is JsonObject root)
        {
            root.Remove("exporter");
            root.Remove("exportedAt");
        }
        return EmptyObjectsAsArrays(node)!;
    }

    private static JsonNode? EmptyObjectsAsArrays(JsonNode? node) => node switch
    {
        JsonObject { Count: 0 } => new JsonArray(),
        JsonObject o => new JsonObject(o.Select(kv => KeyValuePair.Create(kv.Key, EmptyObjectsAsArrays(kv.Value)))),
        JsonArray a => new JsonArray([.. a.Select(EmptyObjectsAsArrays)]),
        _ => node?.DeepClone(),
    };

    /// <summary>The first difference as a path, including key order, or null when equal.</summary>
    private static string? FirstDifference(JsonNode? expected, JsonNode? actual, string path)
    {
        switch (expected, actual)
        {
            case (JsonObject e, JsonObject a):
                var ek = e.Select(kv => kv.Key).ToList();
                var ak = a.Select(kv => kv.Key).ToList();
                if (!ek.SequenceEqual(ak))
                {
                    return $"{path}: keys php [{string.Join(",", ek)}] ours [{string.Join(",", ak)}]";
                }
                return ek.Select(k => FirstDifference(e[k], a[k], path + "." + k)).FirstOrDefault(d => d is not null);
            case (JsonArray e, JsonArray a):
                if (e.Count != a.Count)
                {
                    return $"{path}: {e.Count} items in php, {a.Count} in ours";
                }
                return e.Select((x, i) => FirstDifference(x, a[i], $"{path}[{i}]")).FirstOrDefault(d => d is not null);
            default:
                return JsonNode.DeepEquals(expected, actual) ? null : $"{path}: php {expected?.ToJsonString()} ours {actual?.ToJsonString()}";
        }
    }

    private static JsonObject Load(string path) => JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8))!.AsObject();

    private static string? FindReferenceScript()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "reference", "ms-todo-export.php");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }
        return null;
    }

    private static bool HasPhp()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("php", "--version") { RedirectStandardOutput = true, RedirectStandardError = true });
            p!.WaitForExit(10_000);
            return p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>A minimal HTTP server on 127.0.0.1 that answers from a route table.</summary>
    private sealed class FakeMicrosoftServer : IDisposable
    {
        private readonly HttpListener listener = new();
        private readonly Dictionary<string, string> routes;
        private readonly Task loop;

        public FakeMicrosoftServer(Dictionary<string, string> routes)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Base = $"http://127.0.0.1:{port}";
            this.routes = routes.ToDictionary(kv => kv.Key, kv => kv.Value.Replace("BASE", Base, StringComparison.Ordinal), StringComparer.Ordinal);
            listener.Prefixes.Add(Base + "/");
            listener.Start();
            loop = Task.Run(ServeAsync);
        }

        public string Base { get; }

        public void Dispose()
        {
            listener.Stop();
            listener.Close();
        }

        private async Task ServeAsync()
        {
            while (listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await listener.GetContextAsync();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }
                string key = ctx.Request.HttpMethod + " " + Uri.UnescapeDataString(ctx.Request.Url!.PathAndQuery);
                bool found = routes.TryGetValue(key, out string? body);
                byte[] bytes = Encoding.UTF8.GetBytes(found ? body! : """{"error":{"code":"NotFound","message":"no route"}}""");
                ctx.Response.StatusCode = found ? 200 : 404;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.OutputStream.WriteAsync(bytes);
                ctx.Response.Close();
            }
        }
    }
}
