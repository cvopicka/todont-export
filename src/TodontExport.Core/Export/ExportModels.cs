using TodontExport.Core.Graph;

namespace TodontExport.Core.Export;

/// <summary>What was saved (the same counts the reference writes to manifest.json).</summary>
public sealed class ExportCounts
{
    public int Lists { get; internal set; }

    public int Tasks { get; internal set; }

    public int Completed { get; internal set; }

    public int Steps { get; internal set; }

    /// <summary>Attachment files actually saved.</summary>
    public int Attachments { get; internal set; }

    public int LinkedResources { get; internal set; }

    public int Problems { get; internal set; }

    /// <summary>
    /// Of <see cref="Problems"/>: attachments on lists shared with the person, which Microsoft does
    /// not let a read-only app read (401/403). Explained separately on screen.
    /// </summary>
    public int SharedListAttachmentsNotAllowed { get; internal set; }
}

/// <summary>Something that could not be read and was skipped. Technical; kept for export.json.</summary>
public sealed record ExportProblem(string Where, int Status, string Error);

/// <param name="Folder">The finished export folder.</param>
/// <param name="ReadableFiles">Readable copies written, relative to the folder ("/" separators).</param>
/// <param name="ReadableCopiesError">Set when the readable copies could not be made (export.json is still complete).</param>
public sealed record ExportResult(
    string Folder,
    ExportCounts Counts,
    IReadOnlyList<ExportProblem> Problems,
    IReadOnlyList<string> ReadableFiles,
    string? ReadableCopiesError);

/// <summary>Progress reports, so any front end can show what is happening.</summary>
public abstract record ExportProgress;

public sealed record ExportListStarted(int Number, int Count, TodoListInfo List) : ExportProgress;

public sealed record ExportTasksRead(int Number, int TasksSoFar) : ExportProgress;

public sealed record ExportListFinished(int Number, int Count, TodoListInfo List, int Tasks, int AttachmentFiles, bool Incomplete) : ExportProgress;
