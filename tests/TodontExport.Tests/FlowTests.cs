using System.Text.Json.Nodes;
using TodontExport.Cli;
using TodontExport.Core.Graph;
using TodontExport.Core.SignIn;

namespace TodontExport.Tests;

[TestClass]
public sealed class FlowTests
{
    [TestMethod]
    public async Task Browser_sign_in_success()
    {
        var signIn = new FakeSignIn();
        signIn.Browser.Enqueue(_ => Task.FromResult(SignInResult.Success("tok")));
        var ui = Test.Ui("\n", out var output);
        Assert.AreEqual("tok", await SignInScreens.SignInAsync(ui, signIn));
        StringAssert.Contains(Test.Flat(output), "You are signed in.");
        StringAssert.Contains(Test.Flat(output), "Click Accept");
    }

    [TestMethod]
    public async Task Typing_c_while_waiting_switches_to_a_code()
    {
        var signIn = new FakeSignIn();
        signIn.Browser.Enqueue(FakeSignIn.WaitUntilCanceled);
        signIn.Code.Enqueue(_ => Task.FromResult(SignInResult.Success("tok")));
        var ui = Test.Ui("\nc\n", out var output);
        Assert.AreEqual("tok", await SignInScreens.SignInAsync(ui, signIn));
        CollectionAssert.AreEqual(new[] { "browser", "code" }, signIn.Calls);
        StringAssert.Contains(Test.Flat(output), "Type this code: ABCD-EFGH");
    }

    [TestMethod]
    public async Task No_browser_falls_back_to_a_code_by_itself()
    {
        var signIn = new FakeSignIn();
        signIn.Browser.Enqueue(_ => Task.FromResult(SignInResult.Failure(SignInProblem.BrowserUnavailable)));
        signIn.Code.Enqueue(_ => Task.FromResult(SignInResult.Success("tok")));
        var ui = Test.Ui("\n", out var output);
        Assert.AreEqual("tok", await SignInScreens.SignInAsync(ui, signIn));
        StringAssert.Contains(Test.Flat(output), "sign in with a code instead");
    }

    [TestMethod]
    public async Task Deny_is_explained_and_can_be_retried()
    {
        var signIn = new FakeSignIn();
        signIn.Browser.Enqueue(_ => Task.FromResult(SignInResult.Failure(SignInProblem.Denied)));
        signIn.Browser.Enqueue(_ => Task.FromResult(SignInResult.Success("tok")));
        var ui = Test.Ui("\n\n", out var output);
        Assert.AreEqual("tok", await SignInScreens.SignInAsync(ui, signIn));
        StringAssert.Contains(Test.Flat(output), "access was not allowed");
        Assert.DoesNotContain("access_denied", Test.Flat(output));
    }

    [TestMethod]
    public async Task An_answer_typed_ahead_is_kept_for_the_next_question()
    {
        var signIn = new FakeSignIn();
        signIn.Browser.Enqueue(_ => Task.FromResult(SignInResult.Success("tok")));
        var ui = Test.Ui("\nnext answer\n", out _);
        Assert.AreEqual("tok", await SignInScreens.SignInAsync(ui, signIn));
        Assert.AreEqual("next answer", await ui.NextLineAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task Typing_q_while_waiting_stops()
    {
        var signIn = new FakeSignIn();
        signIn.Browser.Enqueue(FakeSignIn.WaitUntilCanceled);
        var ui = Test.Ui("\nq\n", out _);
        await Assert.ThrowsExactlyAsync<UserQuitException>(() => SignInScreens.SignInAsync(ui, signIn));
    }

    private static List<TodoListInfo> Lists() =>
    [
        TodoLists.FromJson(JsonNode.Parse("""{"id":"a","displayName":"Tasks","isOwner":true,"wellknownListName":"defaultList"}""")!.AsObject()),
        TodoLists.FromJson(JsonNode.Parse("""{"id":"b","displayName":"Groceries","isOwner":false,"isShared":true}""")!.AsObject()),
        TodoLists.FromJson(JsonNode.Parse("""{"id":"c","displayName":"Flagged Emails","isOwner":true,"wellknownListName":"flaggedEmails"}""")!.AsObject()),
    ];

    [TestMethod]
    public async Task Enter_chooses_all_lists_and_names_every_one()
    {
        var ui = Test.Ui("\n", out var output);
        Assert.IsNull(await ListScreens.ChooseListsAsync(ui, Lists()));
        string text = Test.Flat(output);
        StringAssert.Contains(text, "2. Groceries (shared with you)");
        StringAssert.Contains(text, "3. Flagged Emails (emails you flagged in Outlook)");
        StringAssert.Contains(text, "All 3 lists will be saved: - Tasks - Groceries (shared with you) - Flagged Emails (emails you flagged in Outlook)");
    }

    [TestMethod]
    public async Task Numbers_choose_some_lists_and_name_them()
    {
        var ui = Test.Ui("7\n3,1\n", out var output);
        var ids = await ListScreens.ChooseListsAsync(ui, Lists());
        CollectionAssert.AreEqual(new[] { "a", "c" }, ids!.ToArray());
        string text = Test.Flat(output);
        StringAssert.Contains(text, "Please use numbers from 1 to 3.");
        StringAssert.Contains(text, "2 of your 3 lists will be saved: - Tasks - Flagged Emails");
    }

    [TestMethod]
    public async Task Choosing_every_number_is_the_same_as_all()
    {
        var ui = Test.Ui("1-3\n", out _);
        Assert.IsNull(await ListScreens.ChooseListsAsync(ui, Lists()));
    }

    [TestMethod]
    public async Task M_chooses_only_my_own_lists()
    {
        var ui = Test.Ui(" M \n", out var output);
        var ids = await ListScreens.ChooseListsAsync(ui, Lists());
        CollectionAssert.AreEqual(new[] { "a", "c" }, ids!.ToArray());
        StringAssert.Contains(Test.Flat(output), "Type m to save only your own lists.");
    }

    [TestMethod]
    public async Task S_chooses_only_lists_shared_with_me()
    {
        var ui = Test.Ui("s\n", out var output);
        var ids = await ListScreens.ChooseListsAsync(ui, Lists());
        CollectionAssert.AreEqual(new[] { "b" }, ids!.ToArray());
        StringAssert.Contains(Test.Flat(output), "1 of your 3 lists will be saved: - Groceries (shared with you)");
    }

    [TestMethod]
    public async Task Shortcuts_are_not_offered_without_shared_lists()
    {
        var ownOnly = Lists().Where(l => !l.IsSharedWithMe).ToList();
        var ui = Test.Ui("m\n1\n", out var output);
        var ids = await ListScreens.ChooseListsAsync(ui, ownOnly);
        CollectionAssert.AreEqual(new[] { "a" }, ids!.ToArray());
        string text = Test.Flat(output);
        Assert.DoesNotContain("Type m", text);
        StringAssert.Contains(text, "Sorry, I did not understand \"m\"");
    }

    [TestMethod]
    [DataRow("m,s")]
    [DataRow("s m")]
    [DataRow("M, S")]
    [DataRow("m,s,2")]
    [DataRow("all,1")]
    public async Task Mine_plus_shared_is_all_lists(string answer)
    {
        var ui = Test.Ui(answer + "\n", out var output);
        Assert.IsNull(await ListScreens.ChooseListsAsync(ui, Lists()));
        StringAssert.Contains(Test.Flat(output), "All 3 lists will be saved: - Tasks - Groceries (shared with you) - Flagged Emails");
    }

    [TestMethod]
    public async Task Letters_and_numbers_combine_in_list_order()
    {
        var ui = Test.Ui("s,1\n", out var output);
        var ids = await ListScreens.ChooseListsAsync(ui, Lists());
        CollectionAssert.AreEqual(new[] { "a", "b" }, ids!.ToArray());
        StringAssert.Contains(Test.Flat(output), "2 of your 3 lists will be saved: - Tasks - Groceries (shared with you)");
    }

    [TestMethod]
    public async Task Unknown_letters_are_explained_and_asked_again()
    {
        var ui = Test.Ui("m,x\nm\n", out var output);
        var ids = await ListScreens.ChooseListsAsync(ui, Lists());
        CollectionAssert.AreEqual(new[] { "a", "c" }, ids!.ToArray());
        StringAssert.Contains(Test.Flat(output), "Sorry, I did not understand \"m,x\". \"x\" is not a number from the list.");
    }
}
