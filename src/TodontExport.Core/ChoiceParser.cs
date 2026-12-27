namespace TodontExport.Core;

/// <summary>Result of reading a "type numbers" answer such as "1,3" or "2-4".</summary>
public sealed record NumberSelection
{
    /// <summary>The person pressed Enter: use the default.</summary>
    public bool IsDefault { get; init; }

    /// <summary>The person typed 0 (only when "none" is allowed).</summary>
    public bool IsNone { get; init; }

    /// <summary>The chosen numbers, 1-based, sorted, without duplicates.</summary>
    public IReadOnlyList<int> Numbers { get; init; } = [];

    /// <summary>When not null, the answer was not understood; this says why, in plain words.</summary>
    public string? Problem { get; init; }
}

/// <summary>
/// Turns typed answers into choices. Pure logic with no console, so any front end can use it.
/// </summary>
public static class ChoiceParser
{
    /// <summary>
    /// Reads a yes/no answer. Empty input gives <paramref name="defaultAnswer"/>.
    /// Returns null when the answer was not understood.
    /// </summary>
    public static bool? ParseYesNo(string? input, bool defaultAnswer)
    {
        string s = (input ?? "").Trim().ToLowerInvariant();
        return s switch
        {
            "" => defaultAnswer,
            "y" or "yes" => true,
            "n" or "no" => false,
            _ => null,
        };
    }

    /// <summary>
    /// Reads numbers between 1 and <paramref name="max"/>, separated by commas or spaces, with
    /// ranges like "2-4". Empty input means "use the default". "0" means "none" when
    /// <paramref name="allowNone"/> is true.
    /// </summary>
    public static NumberSelection ParseNumbers(string? input, int max, bool allowNone)
    {
        string s = (input ?? "").Trim();
        if (s.Length == 0)
        {
            return new NumberSelection { IsDefault = true };
        }
        if (allowNone && s == "0")
        {
            return new NumberSelection { IsNone = true };
        }

        var chosen = new SortedSet<int>();
        foreach (string part in s.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            string[] ends = part.Split('-');
            if (ends.Length > 2 || !int.TryParse(ends[0], out int from) || !int.TryParse(ends[^1], out int to))
            {
                return Problem($"\"{part}\" is not a number from the list.");
            }
            if (from > to)
            {
                (from, to) = (to, from);
            }
            if (from < 1 || to > max)
            {
                return Problem(max == 1
                    ? "The only number you can choose is 1."
                    : $"Please use numbers from 1 to {max}.");
            }
            for (int n = from; n <= to; n++)
            {
                chosen.Add(n);
            }
        }
        return chosen.Count == 0
            ? Problem("Please type at least one number.")
            : new NumberSelection { Numbers = [.. chosen] };
    }

    private static NumberSelection Problem(string why) => new() { Problem = why };
}
