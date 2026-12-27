using TodontExport.Core;
using TodontExport.Core.Export;
using TodontExport.Core.Graph;
using TodontExport.Core.Platform;
using TodontExport.Core.Readable;

namespace TodontExport.Cli;

public static class ExportScreens
{
    /// <summary>The unfinished folder while an export is running, so error screens can name it.</summary>
    public static string? UnfinishedFolder { get; private set; }

    /// <summary>Runs the export with progress on screen. Returns the result, or null if it could not be saved.</summary>
    public static async Task<ExportResult?> RunAsync(
        ConsoleUi ui, GraphReader graph, IReadOnlyList<TodoListInfo> lists, ExportOptions options, string baseFolder)
    {
        ui.Heading("Saving your lists");
        ui.Say("Your lists are now being read from Microsoft and saved on this computer. Big lists, or lists with many attached files, can take a few minutes.");
        ui.Say("Please keep this window open until it says \"Finished\".");
        ui.Blank();

        string? unfinished = null;
        try
        {
            ExportResult result = await new Exporter(graph).ExportAsync(
                lists, options, baseFolder, p => ShowProgress(ui, p), folder => UnfinishedFolder = unfinished = folder, CancellationToken.None).ConfigureAwait(false);
            UnfinishedFolder = null;
            return result;
        }
        catch (UserQuitException)
        {
            ui.Heading("Stopped");
            ui.Say("You stopped the program while your lists were being saved. Nothing was changed in Microsoft To Do.");
            if (unfinished is not null && Directory.Exists(unfinished))
            {
                ui.Say($"The unfinished folder is incomplete, and you can delete it: {unfinished}");
            }
            ui.Say("You can start the program again at any time.");
            throw new UserQuitException(explained: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ui.Heading("Your lists could not be saved");
            ui.Say($"There was a problem writing files into {baseFolder}. The disk may be full, or the folder may be protected.");
            ui.Say("Please free up some space, or ask the person who helps you with this program, and then start it again.");
            if (unfinished is not null && Directory.Exists(unfinished))
            {
                ui.Say($"An unfinished folder was left here, and you can delete it: {unfinished}");
            }
            ui.Say("Nothing was changed in Microsoft To Do.");
            return null;
        }
    }

    private static void ShowProgress(ConsoleUi ui, ExportProgress progress)
    {
        switch (progress)
        {
            case ExportListStarted s:
                ui.Item($"[{s.Number}/{s.Count}]", ListScreens.Describe(s.List));
                break;
            case ExportTasksRead r when r.TasksSoFar > 0 && r.TasksSoFar % 500 == 0:
                ui.Item("    ", $"... {r.TasksSoFar} tasks so far");
                break;
            case ExportListFinished f:
                string files = f.AttachmentFiles switch { 0 => "", 1 => ", 1 attached file", _ => $", {f.AttachmentFiles} attached files" };
                string tasks = f.Tasks == 1 ? "1 task" : $"{f.Tasks} tasks";
                ui.Item("    ", $"saved: {tasks}{files}." + (f.Incomplete ? " Some of this list could not be read; see the note at the end." : ""));
                break;
        }
    }

    /// <summary>The finish screen: what was saved, where, what each file is, and what to do next.</summary>
    public static async Task FinishedAsync(ConsoleUi ui, ExportResult result, ExportOptions options, IBrowserLauncher opener)
    {
        ExportCounts c = result.Counts;
        ui.Heading("Finished");
        ui.Say("Your To Do lists have been saved. Here is what was saved:");
        ui.Item("-", Plural(c.Lists, "list"));
        ui.Item("-", Plural(c.Tasks, "task") + (options.IncludeCompleted
            ? $" ({c.Completed} of them finished)"
            : " (only tasks that are not finished, as you chose)"));
        ui.Item("-", Plural(c.Steps, "step") + " inside those tasks");
        ui.Item("-", options.DownloadAttachments
            ? Plural(c.Attachments, "attached file")
            : "attached files: not saved, as you chose. Their names and sizes are written down.");
        ui.Item("-", Plural(c.LinkedResources, "link") + " (for example to flagged emails)");

        int blocked = c.SharedListAttachmentsNotAllowed;
        if (blocked > 0)
        {
            ui.Blank();
            ui.Say(blocked == 1
                ? "Note: 1 task on a list shared with you has attached files. Microsoft does not let this program read files attached to someone else's list, so those files were NOT saved. The task itself was saved."
                : $"Note: {blocked} tasks on lists shared with you have attached files. Microsoft does not let this program read files attached to someone else's list, so those files were NOT saved. The tasks themselves were saved.");
            ui.Say("To keep those files, open the tasks in Microsoft To Do and save the files yourself, or ask the person who shared the list.");
        }
        int other = result.Problems.Count - blocked;
        if (other > 0)
        {
            ui.Blank();
            ui.Say(other == 1
                ? "Note: 1 other item could not be read from Microsoft and was skipped. Everything else was saved."
                : $"Note: {other} other items could not be read from Microsoft and were skipped. Everything else was saved.");
            ui.Say("Running this program again later often fixes this. The details are listed at the end of export.json, under \"problems\", for whoever helps you.");
        }

        ui.Blank();
        ui.Say("Your files are in this folder:");
        ui.Item(" ", result.Folder);
        ui.Blank();
        ui.Say("What is in the folder:");
        ui.Item("-", "export.json: all your lists and tasks, for other programs to import.");
        ui.Item("-", "attachments: the files that were attached to your tasks." + (c.Attachments == 0 ? " (Empty this time.)" : ""));
        ui.Item("-", "manifest.json: a checklist that shows whether any file was later changed or damaged.");
        string all = ReadableCopyWriter.AllListsName;
        if (result.ReadableFiles.Contains(all + ".html"))
        {
            ui.Item("-", $"{all}.html: a web page with all your lists. Double-click it to open it in your browser. Finished tasks are folded away: click \"Finished\" to see them. To make a PDF, open the page, choose Print, then \"Save as PDF\".");
        }
        if (result.ReadableFiles.Contains(all + ".csv"))
        {
            ui.Item("-", $"{all}.csv: a spreadsheet with one row per task. It opens in Excel, Numbers or LibreOffice.");
        }
        if (result.ReadableFiles.Contains(all + ".md"))
        {
            ui.Item("-", $"{all}.md: the same as plain text. It opens in any text editor.");
        }
        if (result.ReadableFiles.Any(f => f.StartsWith(ReadableCopyWriter.PerListFolder + "/", StringComparison.Ordinal)))
        {
            ui.Item("-", $"{ReadableCopyWriter.PerListFolder}: the same copies again, one file per list, in case you want to print or share just one list.");
        }
        if (result.ReadableCopiesError is not null)
        {
            ui.Blank();
            ui.Say($"Note: the copies to read ({Screens.DescribeCopies(options.Copies)}) could NOT be made because of an unexpected problem in this program. Your lists are complete in export.json. Please tell the person who helps you with this program.");
        }

        ui.Blank();
        ui.Say("This folder contains your private information. Keep it somewhere safe and do not share it with people you do not trust.");
        ui.Say("This program can only read your lists, and its sign-in has already ended. If you also want to remove its permission from your Microsoft account, go to: https://account.microsoft.com/privacy/app-access");

        ui.Blank();
        while (true)
        {
            string typed = await ui.AskAsync("Open the folder now? (y or n, Enter = yes, q = stop): ").ConfigureAwait(false);
            bool? open = ChoiceParser.ParseYesNo(typed, defaultAnswer: true);
            if (open is null)
            {
                ui.Say($"Sorry, I did not understand \"{typed.Trim()}\". Please type y or n, or just press Enter.");
                continue;
            }
            if (open == true)
            {
                ui.Say(opener.TryOpen(result.Folder)
                    ? "The folder is opening."
                    : "The folder could not be opened from here. You can find it at the path shown above.");
            }
            else
            {
                ui.Say("The folder was not opened. You can find it at the path shown above.");
            }
            return;
        }
    }

    private static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";
}
