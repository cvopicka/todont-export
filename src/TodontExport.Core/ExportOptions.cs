namespace TodontExport.Core;

/// <summary>Readable copies written next to export.json. export.json itself is always written.</summary>
[Flags]
public enum ReadableCopies
{
    None = 0,
    Html = 1,
    Csv = 2,
    Markdown = 4,
}

/// <summary>
/// What the person chose to export. Collected by a front end (text today, maybe a window later)
/// before the export starts; the engine never asks questions itself.
/// </summary>
public sealed record ExportOptions
{
    /// <summary>The choices made when the person presses Enter at every question.</summary>
    public static ExportOptions Defaults { get; } = new();

    public bool IncludeCompleted { get; init; } = true;

    /// <summary>When false, attachment names, sizes and types are still recorded, without the files.</summary>
    public bool DownloadAttachments { get; init; } = true;

    /// <summary>null = all lists (including lists shared with the person); otherwise these list ids.</summary>
    public IReadOnlyList<string>? ListIds { get; init; }

    public ReadableCopies Copies { get; init; } = ReadableCopies.Html;
}
