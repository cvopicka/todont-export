using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TodontExport.Core.Graph;
using TodontExport.Core.Readable;

namespace TodontExport.Core.Export;

/// <summary>
/// Writes the export folder: export.json (Graph data passed through, in the reference's shape),
/// attachments/, and manifest.json. Read-only toward Microsoft: GET requests only.
/// Work happens in "&lt;folder&gt;-incomplete", renamed to the final name only when everything is written.
/// </summary>
public sealed partial class Exporter
{
    public const string IncompleteSuffix = "-incomplete";
    private const string Expand = "$expand=checklistItems,linkedResources";
    private const string AttachmentFields = "$select=id,name,size,contentType,lastModifiedDateTime";

    private readonly GraphReader graph;
    private readonly Func<DateTimeOffset> clock;
    private readonly TimeZoneInfo timeZone;

    /// <param name="timeZone">For dates in the readable copies; this computer's time zone by default.</param>
    public Exporter(GraphReader graph, Func<DateTimeOffset>? clock = null, TimeZoneInfo? timeZone = null)
    {
        this.graph = graph;
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        this.timeZone = timeZone ?? TimeZoneInfo.Local;
    }

    /// <summary>
    /// Exports the chosen lists. Problems with single items are recorded and skipped; the export
    /// carries on. Throws IOException / UnauthorizedAccessException when files cannot be written.
    /// </summary>
    /// <param name="workFolder">Set as soon as the unfinished folder exists, so a front end can name it if something fails.</param>
    public async Task<ExportResult> ExportAsync(
        IReadOnlyList<TodoListInfo> lists,
        ExportOptions options,
        string baseFolder,
        Action<ExportProgress>? progress,
        Action<string>? workFolder,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock();
        string exportedAt = now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "+00:00";
        string finalPath = Path.Combine(baseFolder, OutputLocation.ExportFolderName(now));
        string work = finalPath + IncompleteSuffix;
        if (Directory.Exists(finalPath) || Directory.Exists(work))
        {
            throw new IOException("An export folder with this name already exists: " + finalPath);
        }
        PrivateFiles.CreateFolder(work);
        workFolder?.Invoke(work);
        PrivateFiles.CreateFolder(Path.Combine(work, "attachments"));

        var run = new Run(work, options, progress, cancellationToken);
        List<TodoListInfo> chosen = options.ListIds is null
            ? [.. lists]
            : lists.Where(l => options.ListIds.Contains(l.Id)).ToList();

        var exportLists = new JsonArray();
        for (int i = 0; i < chosen.Count; i++)
        {
            exportLists.Add((JsonNode)await ExportListAsync(run, chosen[i], i + 1, chosen.Count).ConfigureAwait(false));
        }

        var problems = new JsonArray();
        foreach (ExportProblem p in run.Problems)
        {
            problems.Add((JsonNode)new JsonObject { ["where"] = p.Where, ["status"] = p.Status, ["error"] = p.Error });
        }
        var export = new JsonObject
        {
            ["exportedAt"] = exportedAt,
            ["source"] = "Microsoft Graph v1.0 /me/todo",
            ["exporter"] = ExporterBlock(options),
            ["lists"] = exportLists,
            ["problems"] = problems,
        };
        PrivateFiles.WriteJson(Path.Combine(work, "export.json"), export);

        // Readable copies come from the data just saved. A bug here must never cost the person
        // their export: export.json is already complete, so report it and carry on.
        IReadOnlyList<string> readable = [];
        string? readableError = null;
        try
        {
            readable = ReadableCopyWriter.Write(work, export, options.Copies, timeZone, now);
        }
        catch (Exception e) when (e is not (IOException or UnauthorizedAccessException or OperationCanceledException))
        {
            readableError = e.GetType().Name + ": " + e.Message;
        }

        Manifest.Write(work, exportedAt, run.Counts);
        Directory.Move(work, finalPath);
        return new ExportResult(finalPath, run.Counts, run.Problems, readable, readableError);
    }

    private async Task<JsonObject> ExportListAsync(Run run, TodoListInfo list, int number, int count)
    {
        run.Progress?.Invoke(new ExportListStarted(number, count, list));
        JsonObject listJson = list.Raw.DeepClone().AsObject();
        string lid = Uri.EscapeDataString(list.Id);

        var (tasks, expanded, error) = await ReadTasksAsync(run, lid, number).ConfigureAwait(false);
        if (error is not null)
        {
            run.Problem($"the rest of list \"{list.DisplayName}\" after {tasks.Count} tasks", error);
            listJson["exportIncomplete"] = true;
        }

        int filesBefore = run.Counts.Attachments;
        foreach (JsonObject task in tasks)
        {
            await CompleteTaskAsync(run, list, lid, task, expanded).ConfigureAwait(false);
        }

        run.Counts.Lists++;
        run.Counts.Tasks += tasks.Count;
        listJson["tasks"] = new JsonArray([.. tasks]);
        run.Progress?.Invoke(new ExportListFinished(number, count, list, tasks.Count, run.Counts.Attachments - filesBefore, listJson.ContainsKey("exportIncomplete")));
        return listJson;
    }

    /// <summary>
    /// Reads a list's tasks with steps and links included ($expand), leaving out finished tasks on
    /// Microsoft's side when asked. Falls back step by step if Microsoft refuses a form (400).
    /// If reading fails partway, returns the tasks read so far plus the error; Expanded always
    /// describes the form those tasks were read with.
    /// </summary>
    private async Task<(List<JsonObject> Tasks, bool Expanded, GraphException? Error)> ReadTasksAsync(Run run, string lid, int number)
    {
        string filter = run.Options.IncludeCompleted ? "" : "$filter=" + Uri.EscapeDataString("status ne 'completed'");
        var attempts = new List<(string Query, bool Expanded, bool FilterLocally)>
        {
            (Join(Expand, filter), true, false),
            (filter, false, false),
        };
        if (filter.Length > 0)
        {
            attempts.Add(("", false, true));
        }

        for (int i = 0; ; i++)
        {
            var (query, expanded, filterLocally) = attempts[i];
            string path = $"me/todo/lists/{lid}/tasks" + (query.Length > 0 ? "?" + query : "");
            List<JsonObject> tasks;
            GraphException? error = null;
            try
            {
                tasks = await graph.GetAllAsync(path, run.Cancel, n => run.Progress?.Invoke(new ExportTasksRead(number, n))).ConfigureAwait(false);
            }
            catch (GraphException e) when (e.Status == 400 && e.Partial.Count == 0 && i < attempts.Count - 1)
            {
                continue; // Microsoft refused this form of the request; try the simpler one.
            }
            catch (GraphException e)
            {
                tasks = [.. e.Partial];
                error = e;
            }
            if (filterLocally)
            {
                tasks = tasks.Where(t => Str(t["status"]) != "completed").ToList();
            }
            return (tasks, expanded, error);
        }
    }

    private async Task CompleteTaskAsync(Run run, TodoListInfo list, string lid, JsonObject task, bool expanded)
    {
        string taskId = Str(task["id"]) ?? "";
        string tid = Uri.EscapeDataString(taskId);
        string taskName = $"\"{Shorten(Str(task["title"]) ?? "", 60)}\" in \"{list.DisplayName}\"";

        foreach (var (relation, what) in new[] { ("checklistItems", "steps"), ("linkedResources", "links") })
        {
            if (task[relation] is JsonArray)
            {
                continue;
            }
            if (expanded)
            {
                // $expand leaves the key out when there are none (confirmed by spike).
                task[relation] = new JsonArray();
                continue;
            }
            try
            {
                List<JsonObject> items = await graph.GetAllAsync($"me/todo/lists/{lid}/tasks/{tid}/{relation}", run.Cancel).ConfigureAwait(false);
                task[relation] = new JsonArray([.. items]);
            }
            catch (GraphException e)
            {
                task[relation] = new JsonArray();
                AddTaskProblem(task, $"{what}: {e.Message}");
                run.Problem($"{what} of {taskName}", e);
            }
        }
        task.Remove("checklistItems@odata.context");
        task.Remove("linkedResources@odata.context");

        run.Counts.Steps += ((JsonArray)task["checklistItems"]!).Count;
        run.Counts.LinkedResources += ((JsonArray)task["linkedResources"]!).Count;
        if (Str(task["status"]) == "completed")
        {
            run.Counts.Completed++;
        }

        var attachments = new JsonArray();
        task["attachments"] = attachments;
        if (task["hasAttachments"] is JsonValue has && has.TryGetValue(out bool hasAttachments) && hasAttachments)
        {
            await AddAttachmentsAsync(run, list, lid, tid, taskId, taskName, task, attachments).ConfigureAwait(false);
        }
    }

    private async Task AddAttachmentsAsync(Run run, TodoListInfo list, string lid, string tid, string taskId, string taskName, JsonObject task, JsonArray attachments)
    {
        string basePath = $"me/todo/lists/{lid}/tasks/{tid}/attachments";
        List<JsonObject> found;
        try
        {
            found = await ReadAttachmentListAsync(run, basePath).ConfigureAwait(false);
        }
        catch (GraphException e)
        {
            AddTaskProblem(task, "attachments: " + e.Message);
            run.Problem("attachments of " + taskName, e);
            NoteIfSharedListBlocked(run, list, e);
            return;
        }

        foreach (JsonObject att in found)
        {
            string attId = Str(att["id"]) ?? "";
            string name = Str(att["name"]) ?? "file";
            if (!run.Options.DownloadAttachments)
            {
                att.Remove("contentBytes");
                att["exporter"] = new JsonObject { ["downloaded"] = false };
                attachments.Add((JsonNode)att);
                continue;
            }

            JsonObject full;
            try
            {
                full = await graph.GetAsync($"{basePath}/{Uri.EscapeDataString(attId)}", run.Cancel).ConfigureAwait(false);
            }
            catch (GraphException e)
            {
                att.Remove("contentBytes");
                att["exportProblem"] = e.Message;
                attachments.Add((JsonNode)att);
                run.Problem($"attachment \"{name}\" of {taskName}", e);
                NoteIfSharedListBlocked(run, list, e);
                continue;
            }

            string? base64 = Str(full["contentBytes"]);
            full.Remove("contentBytes");
            byte[] bytes = [];
            if (base64 is not null)
            {
                try
                {
                    bytes = Convert.FromBase64String(base64);
                }
                catch (FormatException)
                {
                    bytes = [];
                }
            }
            if (bytes.Length > 0)
            {
                string relative = "attachments/" + AttachmentPrefix(taskId, attId) + "-" + SafeName(name);
                PrivateFiles.WriteBytes(Path.Combine(run.Folder, relative), bytes);
                full["file"] = relative;
                run.Counts.Attachments++;
            }
            attachments.Add((JsonNode)full);
        }
    }

    /// <summary>Attachment list; without downloads, ask only for the descriptive fields (no file contents).</summary>
    private async Task<List<JsonObject>> ReadAttachmentListAsync(Run run, string basePath)
    {
        if (run.Options.DownloadAttachments)
        {
            return await graph.GetAllAsync(basePath, run.Cancel).ConfigureAwait(false);
        }
        try
        {
            return await graph.GetAllAsync(basePath + "?" + AttachmentFields, run.Cancel).ConfigureAwait(false);
        }
        catch (GraphException e) when (e.Status == 400 && e.Partial.Count == 0)
        {
            return await graph.GetAllAsync(basePath, run.Cancel).ConfigureAwait(false);
        }
    }

    private static void NoteIfSharedListBlocked(Run run, TodoListInfo list, GraphException e)
    {
        if (list.IsSharedWithMe && e.Status is 401 or 403)
        {
            run.Counts.SharedListAttachmentsNotAllowed++;
        }
    }

    private static JsonObject ExporterBlock(ExportOptions options)
    {
        var copies = new JsonArray();
        if (options.Copies.HasFlag(ReadableCopies.Html))
        {
            copies.Add((JsonNode?)JsonValue.Create("html"));
        }
        if (options.Copies.HasFlag(ReadableCopies.Csv))
        {
            copies.Add((JsonNode?)JsonValue.Create("csv"));
        }
        if (options.Copies.HasFlag(ReadableCopies.Markdown))
        {
            copies.Add((JsonNode?)JsonValue.Create("markdown"));
        }
        JsonNode lists = options.ListIds is null ? JsonValue.Create("all") : new JsonArray([.. options.ListIds.Select(id => (JsonNode?)JsonValue.Create(id))]);
        return new JsonObject
        {
            ["name"] = AppInfo.Name,
            ["version"] = AppInfo.Version,
            ["options"] = new JsonObject
            {
                ["completed"] = options.IncludeCompleted,
                ["attachments"] = options.DownloadAttachments,
                ["lists"] = lists,
                ["readableCopies"] = copies,
            },
        };
    }

    private static void AddTaskProblem(JsonObject task, string message)
    {
        if (task["exportProblems"] is not JsonArray problems)
        {
            problems = new JsonArray();
            task["exportProblems"] = problems;
        }
        problems.Add((JsonNode?)JsonValue.Create(message));
    }

    /// <summary>First 16 hex characters of SHA-256(taskId + attachmentId), as in the reference.</summary>
    internal static string AttachmentPrefix(string taskId, string attachmentId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(taskId + attachmentId)))[..16];

    /// <summary>The reference's safeName: unusual characters become "_", trimmed, at most 120 characters.</summary>
    internal static string SafeName(string name)
    {
        string s = UnsafeCharacters().Replace(name, "_").Trim(' ', '.');
        if (s.Length == 0)
        {
            s = "file";
        }
        return s.Length > 120 ? s[..120] : s;
    }

    [GeneratedRegex("[^A-Za-z0-9._ -]+")]
    private static partial Regex UnsafeCharacters();

    private static string Join(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : a + "&" + b;

    private static string Shorten(string s, int max)
    {
        var e = StringInfo.GetTextElementEnumerator(s);
        var sb = new StringBuilder();
        int n = 0;
        while (n < max && e.MoveNext())
        {
            sb.Append(e.GetTextElement());
            n++;
        }
        return sb.ToString();
    }

    private static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    /// <summary>State of one export run.</summary>
    private sealed class Run(string folder, ExportOptions options, Action<ExportProgress>? progress, CancellationToken cancel)
    {
        public string Folder { get; } = folder;

        public ExportOptions Options { get; } = options;

        public Action<ExportProgress>? Progress { get; } = progress;

        public CancellationToken Cancel { get; } = cancel;

        public ExportCounts Counts { get; } = new();

        public List<ExportProblem> Problems { get; } = [];

        public void Problem(string where, GraphException e)
        {
            Counts.Problems++;
            Problems.Add(new ExportProblem(where, e.Status, e.Message));
        }
    }
}
