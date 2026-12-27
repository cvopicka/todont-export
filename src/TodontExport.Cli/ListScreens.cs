using TodontExport.Core;
using TodontExport.Core.Graph;

namespace TodontExport.Cli;

public static class ListScreens
{
    /// <summary>Shows the lists and asks which to save. Returns null for "all lists".</summary>
    public static async Task<IReadOnlyList<string>?> ChooseListsAsync(ConsoleUi ui, IReadOnlyList<TodoListInfo> lists)
    {
        ui.Heading("Your lists");
        ui.Say(lists.Count == 1
            ? "Microsoft has 1 list for this account:"
            : $"Microsoft has {lists.Count} lists for this account:");
        int digits = lists.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
        for (int i = 0; i < lists.Count; i++)
        {
            ui.Item((i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(digits) + ".", Describe(lists[i]));
        }
        if (lists.Any(l => l.IsSharedWithMe))
        {
            ui.Blank();
            ui.Say("\"Shared with you\" means someone else made the list and shared it with you. It is saved like your own lists.");
        }
        bool offerShortcuts = lists.Any(l => l.IsSharedWithMe) && lists.Any(l => !l.IsSharedWithMe);
        ui.Blank();
        ui.Say("Which lists do you want to save?");
        ui.Item("-", "Press Enter to save all of them.");
        if (offerShortcuts)
        {
            ui.Item("-", "Type m to save only your own lists.");
            ui.Item("-", "Type s to save only the lists shared with you.");
        }
        ui.Item("-", "Or type the numbers you want, with commas between them, for example: 1,3,5-7");

        string hint = offerShortcuts ? "Enter = all lists, m = mine, s = shared, q = stop" : "Enter = all lists, q = stop";
        while (true)
        {
            string typed = await ui.AskAsync($"Your answer ({hint}): ").ConfigureAwait(false);
            List<TodoListInfo>? chosen = Interpret(typed, lists, offerShortcuts, out string? problem);
            if (chosen is null)
            {
                ui.Say($"Sorry, I did not understand \"{typed.Trim()}\". {problem} Or just press Enter for all lists. To stop, type q.");
                continue;
            }

            // Always say exactly which lists will be saved, by name.
            ui.Blank();
            ui.Say(chosen.Count == lists.Count
                ? (chosen.Count == 1 ? "Your only list will be saved:" : $"All {chosen.Count} lists will be saved:")
                : (chosen.Count == 1 ? $"1 of your {lists.Count} lists will be saved:" : $"{chosen.Count} of your {lists.Count} lists will be saved:"));
            foreach (TodoListInfo list in chosen)
            {
                ui.Item("-", Describe(list));
            }
            return chosen.Count == lists.Count ? null : chosen.Select(l => l.Id).ToList();
        }
    }

    /// <summary>
    /// Turns an answer into the chosen lists, in their original order. Letters and numbers can be
    /// combined: "m,s" = mine + shared, "s,1" = shared lists plus list 1. Returns null (with a
    /// plain-language <paramref name="problem"/>) when the answer is not understood.
    /// </summary>
    internal static List<TodoListInfo>? Interpret(string typed, IReadOnlyList<TodoListInfo> lists, bool offerShortcuts, out string? problem)
    {
        problem = null;
        string[] parts = typed.Trim().ToLowerInvariant().Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Contains("all"))
        {
            return [.. lists];
        }

        var picked = new HashSet<TodoListInfo>();
        var numberParts = new List<string>();
        foreach (string part in parts)
        {
            if (offerShortcuts && part == "m")
            {
                picked.UnionWith(lists.Where(l => !l.IsSharedWithMe));
            }
            else if (offerShortcuts && part == "s")
            {
                picked.UnionWith(lists.Where(l => l.IsSharedWithMe));
            }
            else
            {
                numberParts.Add(part);
            }
        }
        if (numberParts.Count > 0)
        {
            NumberSelection selection = ChoiceParser.ParseNumbers(string.Join(',', numberParts), lists.Count, allowNone: false);
            if (selection.Problem is not null)
            {
                problem = selection.Problem;
                return null;
            }
            picked.UnionWith(selection.Numbers.Select(n => lists[n - 1]));
        }
        return lists.Where(picked.Contains).ToList();
    }

    public static string Describe(TodoListInfo list)
    {
        if (list.IsSharedWithMe)
        {
            return list.DisplayName + " (shared with you)";
        }
        return list.IsFlaggedEmails ? list.DisplayName + " (emails you flagged in Outlook)" : list.DisplayName;
    }
}
