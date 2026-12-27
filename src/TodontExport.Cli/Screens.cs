using TodontExport.Core;

namespace TodontExport.Cli;

/// <summary>
/// Every word the person sees in the text version. Rules (see CLAUDE.md): say what is happening
/// and why, what each choice means and what Enter picks, what comes next, never a technical error.
/// Short sentences that are easy to read aloud over the phone.
/// </summary>
public static class Screens
{
    public static async Task WelcomeAsync(ConsoleUi ui, IReadOnlyList<string>? unfinishedFolders = null)
    {
        ui.Title($"{AppInfo.Name}  (version {AppInfo.Version})");
        ui.Say("This program saves a copy of your Microsoft To Do lists onto this computer.");
        ui.Blank();
        ui.Say("It can only READ your lists. It cannot change or delete anything in Microsoft To Do.");
        ui.Blank();
        ui.Say("What happens next:");
        ui.Item("1.", "You answer three short questions. You can just press Enter to accept the suggested answer.");
        ui.Item("2.", "Your browser opens so you can sign in to Microsoft.");
        ui.Item("3.", "You choose which lists to save, or just press Enter to save all of them.");
        ui.Item("4.", "Your lists are saved in a new folder in your Documents folder.");
        ui.Blank();
        ui.Say("To stop at any time, type q and press Enter.");
        if (unfinishedFolders is { Count: > 0 })
        {
            ui.Blank();
            ui.Say(unfinishedFolders.Count == 1
                ? "Note: an unfinished copy from an earlier run was found. It is incomplete, and you can delete it:"
                : $"Note: {unfinishedFolders.Count} unfinished copies from earlier runs were found. They are incomplete, and you can delete them:");
            foreach (string folder in unfinishedFolders)
            {
                ui.Item("-", folder);
            }
            ui.Say("This program does not delete anything by itself.");
        }
        ui.Blank();
        await ui.PressEnterToAsync("start");
    }

    public static async Task<ExportOptions> AskOptionsAsync(ConsoleUi ui)
    {
        ui.Heading("Question 1 of 3: Finished tasks");
        ui.Say("Do you want to save tasks you have already finished (checked off)?");
        ui.Item("y =", "yes, save finished tasks too. This is the suggested answer.");
        ui.Item("n =", "no, only save tasks that are not finished yet.");
        bool completed = await AskYesNoAsync(ui, defaultAnswer: true);

        ui.Heading("Question 2 of 3: Attached files");
        ui.Say("Some tasks have files attached to them, such as photos or documents. Do you want to save those files too?");
        ui.Item("y =", "yes, save the files. This is the suggested answer.");
        ui.Item("n =", "no, do not save the files. The name and size of each file is still written down, so you know it existed.");
        ui.Say("Good to know: files attached to lists that someone else shared with you cannot be saved. Microsoft does not allow this program to read them. The tasks themselves are saved.");
        bool attachments = await AskYesNoAsync(ui, defaultAnswer: true);

        ui.Heading("Question 3 of 3: Copies you can read");
        ui.Say("Your lists are always saved in a file called export.json. That file is meant for other programs, not for reading yourself.");
        ui.Say("You can also get copies that are easy to read:");
        ui.Item("1 =", "a web page. It opens in your browser. You can print it, or save it as a PDF from the print window. This is the suggested answer.");
        ui.Item("2 =", "a spreadsheet (CSV). It opens in Excel, Numbers or LibreOffice.");
        ui.Item("3 =", "a plain text file (Markdown). It opens in any text editor.");
        ui.Item("4 =", "all three of the above.");
        ui.Say("Type the numbers you want, with commas between them, for example: 1,2\nType 0 if you do not want any copies to read.");
        ReadableCopies copies = await AskCopiesAsync(ui);

        return new ExportOptions
        {
            IncludeCompleted = completed,
            DownloadAttachments = attachments,
            Copies = copies,
        };
    }

    /// <summary>Shows the choices. The sign-in screen that follows asks for Enter.</summary>
    public static void Summary(ConsoleUi ui, ExportOptions options, string baseFolder)
    {
        ui.Heading("Your choices");
        ui.Item("-", options.IncludeCompleted
            ? "Finished tasks: will be saved."
            : "Finished tasks: will NOT be saved. Only tasks that are not finished yet.");
        ui.Item("-", options.DownloadAttachments
            ? "Attached files: will be saved."
            : "Attached files: will NOT be saved. Only their names and sizes are written down.");
        ui.Item("-", "Copies to read: " + DescribeCopies(options.Copies) + ".");
        ui.Item("-", "Which lists: you choose this after signing in.");
        ui.Item("-", $"Where: a new folder inside {baseFolder}");
        ui.Blank();
        ui.Say("If something is not right, type q to stop and start again. Nothing has been read or saved yet.");
    }

    /// <summary>Asked when Microsoft cannot be reached during reading. Returns true to try again.</summary>
    public static async Task<bool> ConnectionLostAsync(ConsoleUi ui)
    {
        ui.Heading("No connection to Microsoft");
        ui.Say("The connection to Microsoft seems to be lost. Everything read so far is kept.");
        ui.Say("Please check that this computer is connected to the internet, for example that Wi-Fi is on. Then try again.");
        await ui.AskAsync("Press Enter to try again (q = stop): ");
        ui.Say("Trying again...");
        return true;
    }

    /// <summary>The last safety net: never a technical error on screen (unless --details was given).</summary>
    public static void UnexpectedError(ConsoleUi ui, Exception error, string? unfinishedFolder, bool showDetails)
    {
        ui.Heading("Something went wrong");
        ui.Say("Something unexpected went wrong in this program, so it stopped. Nothing was changed in Microsoft To Do.");
        if (unfinishedFolder is not null && Directory.Exists(unfinishedFolder))
        {
            ui.Say($"Saving had already started. The unfinished folder is incomplete, and you can delete it: {unfinishedFolder}");
        }
        ui.Say("Please start the program again. If this happens again, ask the person who helps you with this program. They can start it with --details to see more.");
        if (showDetails)
        {
            ui.Blank();
            ui.Say("Details (for the person who helps you):");
            foreach (string line in error.ToString().Split('\n'))
            {
                ui.Item(" ", line.TrimEnd());
            }
        }
    }

    public static void Help(TextWriter output)
    {
        output.WriteLine($"{AppInfo.Name} {AppInfo.Version}");
        output.WriteLine();
        output.WriteLine("Saves a copy of your Microsoft To Do lists onto this computer. Read-only: it never");
        output.WriteLine("changes or deletes anything in Microsoft To Do. Just start it; it guides you step by step.");
        output.WriteLine();
        output.WriteLine("The copy goes into a new folder in your Documents folder:");
        output.WriteLine("  export.json     all lists and tasks (Microsoft Graph format), for other programs");
        output.WriteLine("  attachments/    files attached to tasks");
        output.WriteLine("  manifest.json   counts and SHA-256 checksums of every file");
        output.WriteLine("  todo-lists.*    copies to read (web page, spreadsheet, plain text), if chosen");
        output.WriteLine("  lists/          the same copies, one file per list");
        output.WriteLine();
        output.WriteLine("Options:");
        output.WriteLine("  --help       show this text");
        output.WriteLine("  --version    show the version");
        output.WriteLine("  --details    if something unexpected goes wrong, show technical details");
        output.WriteLine();
        output.WriteLine("To remove its permission from your Microsoft account later:");
        output.WriteLine("  https://account.microsoft.com/privacy/app-access");
    }

    /// <summary>After Ctrl+C or when keyboard input ended.</summary>
    public static void Stopped(TextWriter output)
    {
        output.WriteLine();
        output.WriteLine("  Stopped. Nothing was changed in Microsoft To Do.");
        output.WriteLine("  If saving had already started, an unfinished folder whose name ends in");
        output.WriteLine("  \"-incomplete\" is in your Documents folder. You can delete it.");
    }

    /// <summary>After the person typed q.</summary>
    public static void UserStopped(ConsoleUi ui)
    {
        ui.Heading("Stopped");
        ui.Say("You stopped the program. Nothing was saved, and nothing was changed in Microsoft To Do.");
        ui.Say("You can start it again at any time.");
    }

    public static void CouldNotReadLists(ConsoleUi ui)
    {
        ui.Heading("Your lists could not be read");
        ui.Say("Microsoft did not send your lists. This is usually a short problem on Microsoft's side, or with the internet connection.");
        ui.Say("Please check that this computer is online, wait a few minutes, and then start this program again.");
        ui.Say("Nothing was saved, and nothing was changed in Microsoft To Do.");
    }

    public static void NoLists(ConsoleUi ui)
    {
        ui.Heading("No lists found");
        ui.Say("Microsoft says this account has no To Do lists, so there is nothing to save.");
        ui.Say("If you expected to see lists, you may have signed in with a different Microsoft account. Start this program again and choose the account that has your lists.");
    }

    public static async Task GoodbyeAsync(ConsoleUi ui)
    {
        ui.Blank();
        try
        {
            await ui.PressEnterToAsync("close this window");
        }
        catch (Exception e) when (e is UserQuitException or InputEndedException)
        {
            // Closing anyway.
        }
    }

    public static string DescribeCopies(ReadableCopies copies)
    {
        var names = new List<string>();
        if (copies.HasFlag(ReadableCopies.Html))
        {
            names.Add("web page");
        }
        if (copies.HasFlag(ReadableCopies.Csv))
        {
            names.Add("spreadsheet");
        }
        if (copies.HasFlag(ReadableCopies.Markdown))
        {
            names.Add("plain text");
        }
        return names.Count == 0 ? "none" : string.Join(", ", names);
    }

    private static async Task<bool> AskYesNoAsync(ConsoleUi ui, bool defaultAnswer)
    {
        string hint = defaultAnswer ? "Enter = yes" : "Enter = no";
        while (true)
        {
            string typed = await ui.AskAsync($"Your answer (y or n, {hint}, q = stop): ");
            if (ChoiceParser.ParseYesNo(typed, defaultAnswer) is bool answer)
            {
                return answer;
            }
            ui.Say($"Sorry, I did not understand \"{typed.Trim()}\". Please type y or n, or just press Enter. To stop, type q.");
        }
    }

    private const ReadableCopies AllCopies = ReadableCopies.Html | ReadableCopies.Csv | ReadableCopies.Markdown;

    private static async Task<ReadableCopies> AskCopiesAsync(ConsoleUi ui)
    {
        while (true)
        {
            string typed = await ui.AskAsync("Your answer (Enter = web page only, q = stop): ");
            if (typed.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                return AllCopies;
            }
            NumberSelection sel = ChoiceParser.ParseNumbers(typed, max: 4, allowNone: true);
            if (sel.Problem is not null)
            {
                ui.Say($"Sorry, I did not understand \"{typed.Trim()}\". {sel.Problem} Or just press Enter.");
                continue;
            }
            if (sel.IsDefault)
            {
                return ReadableCopies.Html;
            }
            if (sel.IsNone)
            {
                return ReadableCopies.None;
            }
            var copies = ReadableCopies.None;
            foreach (int n in sel.Numbers)
            {
                copies |= n switch
                {
                    1 => ReadableCopies.Html,
                    2 => ReadableCopies.Csv,
                    3 => ReadableCopies.Markdown,
                    _ => AllCopies,
                };
            }
            return copies;
        }
    }
}
