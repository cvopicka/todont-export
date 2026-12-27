using TodontExport.Cli;
using TodontExport.Core;

namespace TodontExport.Tests;

[TestClass]
public sealed class ScreensTests
{
    private static async Task<(ExportOptions Options, string Output)> RunQuestions(string typed)
    {
        var ui = Test.Ui(typed, out var output);
        ExportOptions options = await Screens.AskOptionsAsync(ui);
        return (options, output.ToString());
    }

    [TestMethod]
    public async Task Enter_at_every_question_gives_the_defaults()
    {
        var (options, _) = await RunQuestions("\n\n\n");
        Assert.AreEqual(ExportOptions.Defaults, options);
        Assert.AreEqual(ReadableCopies.Html, options.Copies);
    }

    [TestMethod]
    public async Task Answers_are_used()
    {
        var (options, _) = await RunQuestions("n\nno\n2,3\n");
        Assert.IsFalse(options.IncludeCompleted);
        Assert.IsFalse(options.DownloadAttachments);
        Assert.AreEqual(ReadableCopies.Csv | ReadableCopies.Markdown, options.Copies);
    }

    [TestMethod]
    [DataRow("4")]
    [DataRow("all")]
    [DataRow(" ALL ")]
    [DataRow("1,2,3")]
    [DataRow("2,4")]
    public async Task All_readable_copies(string answer)
    {
        var (options, _) = await RunQuestions($"\n\n{answer}\n");
        Assert.AreEqual(ReadableCopies.Html | ReadableCopies.Csv | ReadableCopies.Markdown, options.Copies);
    }

    [TestMethod]
    public async Task Zero_means_no_readable_copies()
    {
        var (options, _) = await RunQuestions("\n\n0\n");
        Assert.AreEqual(ReadableCopies.None, options.Copies);
    }

    [TestMethod]
    public async Task Unclear_answers_are_asked_again_in_plain_words()
    {
        var (options, output) = await RunQuestions("maybe\ny\n\n9\n1\n");
        Assert.IsTrue(options.IncludeCompleted);
        Assert.AreEqual(ReadableCopies.Html, options.Copies);
        StringAssert.Contains(output, "Sorry, I did not understand \"maybe\"");
        StringAssert.Contains(output, "Please use numbers from 1 to 4.");
    }

    [TestMethod]
    [DataRow("q")]
    [DataRow("Q")]
    [DataRow(" quit ")]
    [DataRow("exit")]
    [DataRow("stop")]
    [DataRow("end")]
    public async Task Quit_words_stop_at_any_question(string word)
    {
        await Assert.ThrowsExactlyAsync<UserQuitException>(() => RunQuestions($"\n{word}\n"));
    }

    [TestMethod]
    public async Task Quit_works_at_press_enter_prompts_too()
    {
        var ui = Test.Ui("q\n", out _);
        await Assert.ThrowsExactlyAsync<UserQuitException>(() => Screens.WelcomeAsync(ui));
    }

    [TestMethod]
    public async Task Closed_input_stops_instead_of_looping()
    {
        await Assert.ThrowsExactlyAsync<InputEndedException>(() => RunQuestions("maybe\n"));
    }

    [TestMethod]
    public void Long_text_is_wrapped_to_the_width()
    {
        var ui = Test.Ui("", out var output, width: 40);
        ui.Item("1 =", "a web page. It opens in your browser. You can print it, or save it as a PDF.");
        string[] lines = output.ToString().TrimEnd().Split(Environment.NewLine);
        Assert.IsGreaterThan(1, lines.Length);
        Assert.IsTrue(lines.All(l => l.Length <= 40), string.Join("|", lines));
        // Wrapped lines line up under the text, not under the marker.
        Assert.IsTrue(lines.Skip(1).All(l => l.StartsWith(new string(' ', 8), StringComparison.Ordinal)));
    }
}
