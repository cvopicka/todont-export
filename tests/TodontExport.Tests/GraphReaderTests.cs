using System.Net;
using System.Text.Json.Nodes;
using TodontExport.Core.Graph;

namespace TodontExport.Tests;

[TestClass]
public sealed class GraphReaderTests
{
    private static GraphReader Reader(FakeHttp fake, List<TimeSpan>? waits = null, Func<CancellationToken, Task<string?>>? signInAgain = null) =>
        new(new HttpClient(fake), Test.Endpoints, "tok-1", signInAgain ?? (_ => Task.FromResult<string?>(null)), delay: Test.NoDelay(waits));

    [TestMethod]
    public async Task Follows_pages_and_sends_the_token()
    {
        var fake = new FakeHttp((req, _) => req.RequestUri!.Query.Contains("skip", StringComparison.Ordinal)
            ? FakeHttp.Json(HttpStatusCode.OK, """{"value":[{"id":"3"}]}""")
            : FakeHttp.Json(HttpStatusCode.OK, """{"value":[{"id":"1"},{"id":"2"}],"@odata.nextLink":"https://graph.test/v1.0/me/todo/lists?$skip=2"}"""));
        List<JsonObject> items = await Reader(fake).GetAllAsync("me/todo/lists", CancellationToken.None);

        CollectionAssert.AreEqual(new[] { "1", "2", "3" }, items.Select(i => i["id"]!.ToString()).ToArray());
        Assert.AreEqual("https://graph.test/v1.0/me/todo/lists", fake.Requests[0].Url);
        Assert.IsTrue(fake.Requests.All(r => r.Method == HttpMethod.Get && r.Auth == "Bearer tok-1"));
    }

    [TestMethod]
    public async Task Waits_when_Microsoft_asks_to_slow_down()
    {
        int calls = 0;
        var fake = new FakeHttp((_, _) =>
        {
            if (++calls == 1)
            {
                var slow = FakeHttp.Json(HttpStatusCode.TooManyRequests, "{}");
                slow.Headers.Add("Retry-After", "7");
                return slow;
            }
            return calls == 2 ? FakeHttp.Json(HttpStatusCode.ServiceUnavailable, "{}") : FakeHttp.Json(HttpStatusCode.OK, """{"value":[]}""");
        });
        var waits = new List<TimeSpan>();
        await Reader(fake, waits).GetAsync("me/todo/lists", CancellationToken.None);
        CollectionAssert.AreEqual(new[] { 7.0, 4.0 }, waits.Select(w => w.TotalSeconds).ToArray()); // Retry-After, then 2^2
    }

    [TestMethod]
    public async Task Gives_up_after_too_many_attempts()
    {
        var fake = new FakeHttp((_, _) => FakeHttp.Json(HttpStatusCode.TooManyRequests, "{}"));
        var e = await Assert.ThrowsExactlyAsync<GraphException>(() => Reader(fake).GetAsync("x", CancellationToken.None));
        Assert.AreEqual(429, e.Status);
        Assert.HasCount(GraphReader.MaxAttempts, fake.Requests);
    }

    [TestMethod]
    public async Task Expired_sign_in_asks_for_a_new_one_once()
    {
        var fake = new FakeHttp((req, _) => req.Headers.Authorization!.Parameter == "tok-2"
            ? FakeHttp.Json(HttpStatusCode.OK, """{"value":[]}""")
            : FakeHttp.Json(HttpStatusCode.Unauthorized, """{"error":{"code":"InvalidAuthenticationToken","message":"expired"}}"""));
        int asked = 0;
        var reader = Reader(fake, signInAgain: _ => { asked++; return Task.FromResult<string?>("tok-2"); });
        await reader.GetAsync("a", CancellationToken.None);
        await reader.GetAsync("b", CancellationToken.None); // keeps using the new token
        Assert.AreEqual(1, asked);
        Assert.AreEqual("Bearer tok-2", fake.Requests[^1].Auth);
    }

    [TestMethod]
    public async Task Not_allowed_item_does_not_ask_to_sign_in_again()
    {
        // Microsoft answers 401 accessDenied for files on someone else's shared list, while the
        // sign-in itself is fine (the small check request works).
        var fake = new FakeHttp((req, _) => req.RequestUri!.AbsolutePath.EndsWith("/attachments", StringComparison.Ordinal)
            ? FakeHttp.Json(HttpStatusCode.Unauthorized, """{"error":{"code":"accessDenied","message":"Access denied"}}""")
            : FakeHttp.Json(HttpStatusCode.OK, """{"value":[]}"""));
        int asked = 0;
        var reader = Reader(fake, signInAgain: _ => { asked++; return Task.FromResult<string?>("tok-2"); });
        var e = await Assert.ThrowsExactlyAsync<GraphException>(() => reader.GetAsync("me/todo/lists/L/tasks/T/attachments", CancellationToken.None));
        Assert.AreEqual(401, e.Status);
        Assert.AreEqual(0, asked);
        StringAssert.Contains(e.Message, "accessDenied");
    }

    [TestMethod]
    public async Task Still_unauthorized_after_signing_in_again_is_an_error()
    {
        var fake = new FakeHttp((_, _) => FakeHttp.Json(HttpStatusCode.Unauthorized, "{}"));
        var reader = Reader(fake, signInAgain: _ => Task.FromResult<string?>("tok-2"));
        var e = await Assert.ThrowsExactlyAsync<GraphException>(() => reader.GetAsync("a", CancellationToken.None));
        Assert.AreEqual(401, e.Status);
        StringAssert.Contains(e.Message, "after signing in again");
    }

    [TestMethod]
    public async Task Errors_keep_what_was_read_so_far()
    {
        var fake = new FakeHttp((req, _) => req.RequestUri!.Query.Contains("skip", StringComparison.Ordinal)
            ? FakeHttp.Json(HttpStatusCode.Forbidden, """{"error":{"code":"Forbidden","message":"no"}}""")
            : FakeHttp.Json(HttpStatusCode.OK, """{"value":[{"id":"1"}],"@odata.nextLink":"https://graph.test/v1.0/x?$skip=1"}"""));
        var e = await Assert.ThrowsExactlyAsync<GraphException>(() => Reader(fake).GetAllAsync("x", CancellationToken.None));
        Assert.AreEqual(403, e.Status);
        Assert.HasCount(1, e.Partial);
        StringAssert.Contains(e.Message, "Forbidden: no");
    }

    [TestMethod]
    public async Task Never_sends_the_token_outside_Graph()
    {
        var fake = new FakeHttp((_, _) => FakeHttp.Json(HttpStatusCode.OK,
            """{"value":[],"@odata.nextLink":"https://evil.test/v1.0/steal"}"""));
        await Assert.ThrowsExactlyAsync<GraphException>(() => Reader(fake).GetAllAsync("x", CancellationToken.None));
        Assert.HasCount(1, fake.Requests);
    }

    [TestMethod]
    public void Lists_are_described_from_Graph_fields()
    {
        var own = TodoLists.FromJson(JsonNode.Parse("""{"id":"a","displayName":"Tasks","isOwner":true,"isShared":false,"wellknownListName":"defaultList"}""")!.AsObject());
        var shared = TodoLists.FromJson(JsonNode.Parse("""{"id":"b","displayName":"Groceries","isOwner":false,"isShared":true,"wellknownListName":"none"}""")!.AsObject());
        var flagged = TodoLists.FromJson(JsonNode.Parse("""{"id":"c","displayName":"Flagged Emails","wellknownListName":"flaggedEmails"}""")!.AsObject());
        Assert.IsFalse(own.IsSharedWithMe);
        Assert.IsTrue(shared.IsSharedWithMe);
        Assert.IsNull(shared.WellKnownName);
        Assert.IsTrue(flagged.IsFlaggedEmails);
        Assert.IsTrue(flagged.IsOwner); // missing isOwner = own list
    }
}
