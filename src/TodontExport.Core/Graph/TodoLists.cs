using System.Text.Json.Nodes;

namespace TodontExport.Core.Graph;

/// <summary>One To Do list as Microsoft returns it, plus the fields the front end needs.</summary>
/// <param name="Raw">The list exactly as Microsoft sent it (written to export.json unchanged).</param>
public sealed record TodoListInfo(
    string Id,
    string DisplayName,
    bool IsOwner,
    bool IsShared,
    string? WellKnownName,
    JsonObject Raw)
{
    /// <summary>Someone else's list that is shared with this person.</summary>
    public bool IsSharedWithMe => !IsOwner;

    public bool IsFlaggedEmails => WellKnownName == "flaggedEmails";
}

public static class TodoLists
{
    public static async Task<IReadOnlyList<TodoListInfo>> ReadAllAsync(GraphReader graph, CancellationToken cancellationToken)
    {
        List<JsonObject> raw = await graph.GetAllAsync("me/todo/lists", cancellationToken).ConfigureAwait(false);
        return raw.Select(FromJson).ToList();
    }

    public static TodoListInfo FromJson(JsonObject list)
    {
        string? wellKnown = Str(list["wellknownListName"]);
        return new TodoListInfo(
            Str(list["id"]) ?? "",
            Str(list["displayName"]) is { Length: > 0 } name ? name : "(no name)",
            Bool(list["isOwner"]) ?? true,
            Bool(list["isShared"]) ?? false,
            wellKnown is null or "none" ? null : wellKnown,
            list);
    }

    private static string? Str(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    private static bool? Bool(JsonNode? node) => node is JsonValue v && v.TryGetValue(out bool b) ? b : null;
}
