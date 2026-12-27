using System.Text;
using System.Threading.Channels;

namespace TodontExport.Cli;

/// <summary>Thrown when there is no more keyboard input (for example, input was closed).</summary>
public sealed class InputEndedException : Exception
{
    public InputEndedException()
        : base("No more keyboard input.")
    {
    }
}

/// <summary>Thrown when the person types q (or quit, exit, stop, end) to stop the program.</summary>
public sealed class UserQuitException : Exception
{
    public UserQuitException()
        : base("The person chose to stop.")
    {
    }

    /// <param name="explained">True when a screen already told the person what stopping means.</param>
    public UserQuitException(bool explained)
        : this()
    {
        Explained = explained;
    }

    public bool Explained { get; }
}

/// <summary>
/// Writes wrapped, indented text and reads answers. Lines are read in the background into a
/// queue, so the program can wait for "a typed line OR something else" (e.g. the browser
/// sign-in) without losing what was typed. Takes a reader and writer so tests can drive whole
/// screens without a real console.
/// </summary>
public sealed class ConsoleUi
{
    private const int Indent = 2;
    private static readonly string[] QuitWords = ["q", "quit", "exit", "stop", "end"];

    private readonly TextWriter output;
    private readonly int width;
    private readonly Channel<string> lines = Channel.CreateUnbounded<string>();
    private readonly Lock writeLock = new();
    private readonly Lock pushBackLock = new();
    private readonly Stack<string> pushedBack = new();

    public ConsoleUi(TextReader input, TextWriter output, int width = 78)
    {
        this.output = output;
        this.width = width;
        var reader = new Thread(() => Pump(input)) { IsBackground = true, Name = "keyboard input" };
        reader.Start();
    }

    public static ConsoleUi ForRealConsole()
    {
        int width = 78;
        if (!Console.IsOutputRedirected)
        {
            try
            {
                width = Math.Clamp(Console.WindowWidth - 1, 40, 78);
            }
            catch (IOException)
            {
                // No real window size available; keep the default.
            }
        }
        return new ConsoleUi(Console.In, Console.Out, width);
    }

    public static bool IsQuit(string typed) =>
        QuitWords.Contains(typed.Trim().ToLowerInvariant());

    public void Blank() => Write(_ => output.WriteLine());

    /// <summary>A screen title, underlined with "=".</summary>
    public void Title(string text) => Write(_ =>
    {
        output.WriteLine();
        output.WriteLine(Pad(Indent) + text);
        output.WriteLine(Pad(Indent) + new string('=', text.Length));
    });

    /// <summary>A section heading, underlined with "-".</summary>
    public void Heading(string text) => Write(_ =>
    {
        output.WriteLine();
        output.WriteLine(Pad(Indent) + text);
        output.WriteLine(Pad(Indent) + new string('-', text.Length));
    });

    /// <summary>A paragraph, word-wrapped to the window. "\n" starts a new line.</summary>
    public void Say(string text) => Write(_ => WriteWrapped(text, Indent, Indent));

    /// <summary>An item such as "  1. text" or "  y = text", with wrapped lines lined up.</summary>
    public void Item(string marker, string text)
    {
        int first = Indent + 2;
        Write(_ => WriteWrapped(marker + " " + text, first, first + marker.Length + 1));
    }

    /// <summary>
    /// Shows a prompt and returns what was typed. Throws <see cref="UserQuitException"/> when the
    /// person typed a quit word.
    /// </summary>
    public async Task<string> AskAsync(string prompt, CancellationToken cancellationToken = default)
    {
        Write(_ =>
        {
            output.Write(Pad(Indent) + prompt);
            output.Flush();
        });
        string typed = await NextLineAsync(cancellationToken).ConfigureAwait(false);
        if (IsQuit(typed))
        {
            throw new UserQuitException();
        }
        return typed;
    }

    public Task PressEnterToAsync(string what) => AskAsync($"Press Enter to {what}. ");

    /// <summary>The next typed line, without a prompt and without quit handling.</summary>
    public async Task<string> NextLineAsync(CancellationToken cancellationToken)
    {
        lock (pushBackLock)
        {
            if (pushedBack.TryPop(out string? earlier))
            {
                return earlier;
            }
        }
        try
        {
            return await lines.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            throw new InputEndedException();
        }
    }

    /// <summary>Puts a line back so the next read returns it (used when a wait ends before the line was needed).</summary>
    public void PushBack(string line)
    {
        lock (pushBackLock)
        {
            pushedBack.Push(line);
        }
    }

    private void Pump(TextReader input)
    {
        try
        {
            while (input.ReadLine() is string line)
            {
                lines.Writer.TryWrite(line);
            }
        }
        catch (IOException)
        {
            // Input went away; treat like the end of input.
        }
        finally
        {
            lines.Writer.TryComplete();
        }
    }

    private void Write(Action<TextWriter> write)
    {
        lock (writeLock)
        {
            write(output);
            output.Flush();
        }
    }

    private void WriteWrapped(string text, int firstIndent, int nextIndent)
    {
        foreach (string paragraph in text.Split('\n'))
        {
            int indent = firstIndent;
            var line = new StringBuilder();
            foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && indent + line.Length + 1 + word.Length > width)
                {
                    output.WriteLine(Pad(indent) + line);
                    line.Clear();
                    indent = nextIndent;
                }
                if (line.Length > 0)
                {
                    line.Append(' ');
                }
                line.Append(word);
            }
            output.WriteLine(line.Length > 0 ? Pad(indent) + line : "");
            firstIndent = nextIndent;
        }
    }

    private static string Pad(int n) => new(' ', n);
}
