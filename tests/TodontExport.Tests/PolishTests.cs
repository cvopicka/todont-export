using System.Net;
using TodontExport.Cli;
using TodontExport.Core;
using TodontExport.Core.Graph;

namespace TodontExport.Tests;

[TestClass]
public sealed class PolishTests
{
    private static GraphReader Reader(FakeHttp fake, Func<CancellationToken, Task<bool>> onConnectionLost) =>
        new(new HttpClient(fake), Test.Endpoints, "tok", _ => Task.FromResult<string?>(null), delay: Test.NoDelay(), onConnectionLost: onConnectionLost);

    [TestMethod]
    public async Task Lost_connection_pauses_and_continues_when_asked()
    {
        int calls = 0;
        var fake = new FakeHttp((_, _) => ++calls <= 3
            ? throw new HttpRequestException("offline")
            : FakeHttp.Json(HttpStatusCode.OK, """{"value":[]}"""));
        int asked = 0;
        await Reader(fake, _ => { asked++; return Task.FromResult(true); }).GetAsync("x", CancellationToken.None);
        Assert.AreEqual(1, asked);
        Assert.AreEqual(4, calls);
    }

    [TestMethod]
    public async Task Lost_connection_can_keep_being_retried_beyond_the_normal_limit()
    {
        int calls = 0;
        var fake = new FakeHttp((_, _) => ++calls <= 20
            ? throw new HttpRequestException("offline")
            : FakeHttp.Json(HttpStatusCode.OK, """{"value":[]}"""));
        int asked = 0;
        await Reader(fake, _ => { asked++; return Task.FromResult(true); }).GetAsync("x", CancellationToken.None);
        Assert.IsGreaterThan(GraphReader.MaxAttempts, calls);
        Assert.AreEqual(6, asked); // every 3 failures
    }

    [TestMethod]
    public async Task Lost_connection_gives_up_when_told_to()
    {
        var fake = new FakeHttp((_, _) => throw new HttpRequestException("offline"));
        var e = await Assert.ThrowsExactlyAsync<GraphException>(() =>
            Reader(fake, _ => Task.FromResult(false)).GetAsync("x", CancellationToken.None));
        Assert.AreEqual(0, e.Status);
    }

    [TestMethod]
    public async Task Typing_q_at_the_connection_question_stops()
    {
        var fake = new FakeHttp((_, _) => throw new HttpRequestException("offline"));
        var ui = Test.Ui("q\n", out var output);
        await Assert.ThrowsExactlyAsync<UserQuitException>(() =>
            Reader(fake, _ => Screens.ConnectionLostAsync(ui)).GetAsync("x", CancellationToken.None));
        StringAssert.Contains(Test.Flat(output), "Everything read so far is kept.");
    }

    [TestMethod]
    public void Unfinished_folders_are_found_and_named()
    {
        string root = Path.Combine(Path.GetTempPath(), "todont-unfinished-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "ms-todo-export-20261128-100000-incomplete"));
            Directory.CreateDirectory(Path.Combine(root, "ms-todo-export-20261128-110000")); // finished: not reported
            Directory.CreateDirectory(Path.Combine(root, "something-else-incomplete"));
            var found = OutputLocation.FindUnfinished(root);
            CollectionAssert.AreEqual(new[] { Path.Combine(root, "ms-todo-export-20261128-100000-incomplete") }, found.ToArray());

            var ui = Test.Ui("\n", out var output);
            Screens.WelcomeAsync(ui, found).GetAwaiter().GetResult();
            string text = Test.Flat(output);
            StringAssert.Contains(text, "an unfinished copy from an earlier run was found");
            StringAssert.Contains(text, "ms-todo-export-20261128-100000-incomplete");
            StringAssert.Contains(text, "does not delete anything by itself");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    public void Missing_documents_folder_finds_nothing() =>
        Assert.IsEmpty(OutputLocation.FindUnfinished(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid())));

    [TestMethod]
    public void Unexpected_errors_are_plain_unless_details_are_asked_for()
    {
        var error = new InvalidOperationException("internal thing broke");
        var plain = Test.Ui("", out var plainOutput);
        Screens.UnexpectedError(plain, error, unfinishedFolder: null, showDetails: false);
        string text = Test.Flat(plainOutput);
        StringAssert.Contains(text, "Nothing was changed in Microsoft To Do.");
        StringAssert.Contains(text, "--details");
        Assert.DoesNotContain("InvalidOperationException", text);
        Assert.DoesNotContain("internal thing broke", text);

        var detailed = Test.Ui("", out var detailedOutput);
        Screens.UnexpectedError(detailed, error, unfinishedFolder: null, showDetails: true);
        StringAssert.Contains(Test.Flat(detailedOutput), "InvalidOperationException: internal thing broke");
    }

    [TestMethod]
    public void Help_explains_the_program_and_options()
    {
        var output = new StringWriter();
        Screens.Help(output);
        string text = output.ToString();
        StringAssert.Contains(text, "never");
        StringAssert.Contains(text, "--version");
        StringAssert.Contains(text, "--details");
        StringAssert.Contains(text, "export.json");
        StringAssert.Contains(text, "https://account.microsoft.com/privacy/app-access");
    }
}
