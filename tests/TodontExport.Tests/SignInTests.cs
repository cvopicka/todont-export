using System.Net;
using System.Security.Cryptography;
using System.Text;
using TodontExport.Core;
using TodontExport.Core.SignIn;

namespace TodontExport.Tests;

[TestClass]
public sealed class SignInTests
{
    [TestMethod]
    public void Pkce_challenge_is_the_sha256_of_the_verifier()
    {
        string verifier = Pkce.NewVerifier();
        string expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.AreEqual(expected, Pkce.ChallengeFor(verifier));
        Assert.AreNotEqual(Pkce.NewVerifier(), verifier);
        Assert.IsGreaterThanOrEqualTo(43, verifier.Length);
    }

    [TestMethod]
    public void Result_text_never_contains_the_token()
    {
        Assert.DoesNotContain("secret-token", SignInResult.Success("secret-token").ToString());
    }

    /// <summary>Token endpoint that checks the PKCE verifier against the challenge the browser saw.</summary>
    private static FakeHttp TokenEndpoint(ScriptedBrowserHolder holder) => new((req, body) =>
    {
        var form = Test.Form(body);
        var authorize = Test.Form(new Uri(holder.Browser!.OpenedUrl!).Query.TrimStart('?'));
        bool ok = req.RequestUri!.AbsolutePath.EndsWith("/token", StringComparison.Ordinal)
            && form["grant_type"] == "authorization_code"
            && form["code"] == "the-code"
            && form["client_id"] == ServiceEndpoints.ClientId
            && form["redirect_uri"] == authorize["redirect_uri"]
            && Pkce.ChallengeFor(form["code_verifier"]) == authorize["code_challenge"];
        return ok
            ? FakeHttp.Json(HttpStatusCode.OK, """{"access_token":"tok-1","expires_in":3600}""")
            : FakeHttp.Json(HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"bad"}""");
    });

    private sealed class ScriptedBrowserHolder
    {
        public ScriptedBrowser? Browser { get; set; }
    }

    [TestMethod]
    public async Task Browser_sign_in_succeeds_and_shows_the_success_page()
    {
        var holder = new ScriptedBrowserHolder();
        string? page = null;
        holder.Browser = new ScriptedBrowser(async url =>
            page = await ScriptedBrowser.RedirectAsync(url, q => $"code=the-code&state={q["state"]}"));
        using var http = new HttpClient(TokenEndpoint(holder));
        var signIn = new MicrosoftSignIn(http, Test.Endpoints, holder.Browser);

        SignInResult result = await signIn.SignInWithBrowserAsync(CancellationToken.None);
        await holder.Browser.Running!;

        Assert.AreEqual("tok-1", result.AccessToken);
        StringAssert.Contains(page, "You are signed in.");
        var authorize = Test.Form(new Uri(holder.Browser.OpenedUrl!).Query.TrimStart('?'));
        Assert.AreEqual(ServiceEndpoints.Scope, authorize["scope"]);
        Assert.AreEqual("S256", authorize["code_challenge_method"]);
        StringAssert.StartsWith(authorize["redirect_uri"], "http://localhost:");
    }

    [TestMethod]
    public async Task Browser_sign_in_ignores_other_requests_like_favicon()
    {
        var holder = new ScriptedBrowserHolder();
        holder.Browser = new ScriptedBrowser(async url =>
        {
            var q = Test.Form(new Uri(url).Query.TrimStart('?'));
            using var client = new HttpClient();
            using var favicon = await client.GetAsync(q["redirect_uri"] + "favicon.ico");
            Assert.AreEqual(HttpStatusCode.NotFound, favicon.StatusCode);
            await ScriptedBrowser.RedirectAsync(url, qq => $"code=the-code&state={qq["state"]}");
        });
        using var http = new HttpClient(TokenEndpoint(holder));
        SignInResult result = await new MicrosoftSignIn(http, Test.Endpoints, holder.Browser).SignInWithBrowserAsync(CancellationToken.None);
        await holder.Browser.Running!;
        Assert.IsTrue(result.Succeeded);
    }

    [TestMethod]
    public async Task Browser_sign_in_rejects_a_reply_with_the_wrong_state()
    {
        var holder = new ScriptedBrowserHolder();
        string? page = null;
        holder.Browser = new ScriptedBrowser(async url =>
            page = await ScriptedBrowser.RedirectAsync(url, _ => "code=the-code&state=forged"));
        using var http = new HttpClient(TokenEndpoint(holder));
        SignInResult result = await new MicrosoftSignIn(http, Test.Endpoints, holder.Browser).SignInWithBrowserAsync(CancellationToken.None);
        await holder.Browser.Running!;
        Assert.AreEqual(SignInProblem.Refused, result.Problem);
        StringAssert.Contains(page, "Sign-in did not finish.");
    }

    [TestMethod]
    public async Task Browser_sign_in_reports_deny()
    {
        var holder = new ScriptedBrowserHolder();
        holder.Browser = new ScriptedBrowser(async url =>
            await ScriptedBrowser.RedirectAsync(url, q => $"error=access_denied&error_description=user+said+no&state={q["state"]}"));
        using var http = new HttpClient(TokenEndpoint(holder));
        SignInResult result = await new MicrosoftSignIn(http, Test.Endpoints, holder.Browser).SignInWithBrowserAsync(CancellationToken.None);
        Assert.AreEqual(SignInProblem.Denied, result.Problem);
    }

    [TestMethod]
    public async Task No_browser_means_browser_unavailable()
    {
        using var http = new HttpClient(new FakeHttp((_, _) => throw new InvalidOperationException("no request expected")));
        SignInResult result = await new MicrosoftSignIn(http, Test.Endpoints, new NoBrowser()).SignInWithBrowserAsync(CancellationToken.None);
        Assert.AreEqual(SignInProblem.BrowserUnavailable, result.Problem);
    }

    [TestMethod]
    public async Task Browser_sign_in_can_be_canceled()
    {
        var browser = new ScriptedBrowser(_ => Task.CompletedTask); // the person never finishes
        using var http = new HttpClient(new FakeHttp((_, _) => throw new InvalidOperationException()));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        SignInResult result = await new MicrosoftSignIn(http, Test.Endpoints, browser).SignInWithBrowserAsync(cts.Token);
        Assert.AreEqual(SignInProblem.Canceled, result.Problem);
    }

    private static FakeHttp DeviceCodeServer(params string[] tokenReplies)
    {
        var replies = new Queue<string>(tokenReplies);
        return new FakeHttp((req, body) =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/devicecode", StringComparison.Ordinal))
            {
                Assert.AreEqual(ServiceEndpoints.Scope, Test.Form(body)["scope"]);
                return FakeHttp.Json(HttpStatusCode.OK,
                    """{"device_code":"dev-1","user_code":"ABCD-EFGH","verification_uri":"https://microsoft.com/link","expires_in":900,"interval":5}""");
            }
            Assert.AreEqual("dev-1", Test.Form(body)["device_code"]);
            string reply = replies.Dequeue();
            return FakeHttp.Json(reply.Contains("access_token", StringComparison.Ordinal) ? HttpStatusCode.OK : HttpStatusCode.BadRequest, reply);
        });
    }

    [TestMethod]
    public async Task Code_sign_in_waits_politely_then_succeeds()
    {
        var waits = new List<TimeSpan>();
        using var http = new HttpClient(DeviceCodeServer(
            """{"error":"authorization_pending"}""",
            """{"error":"slow_down"}""",
            """{"error":"authorization_pending"}""",
            """{"access_token":"tok-2"}"""));
        DeviceCodeInfo? shown = null;
        SignInResult result = await new MicrosoftSignIn(http, Test.Endpoints, new NoBrowser(), Test.NoDelay(waits))
            .SignInWithCodeAsync(info => shown = info, CancellationToken.None);

        Assert.AreEqual("tok-2", result.AccessToken);
        Assert.AreEqual("ABCD-EFGH", shown!.UserCode);
        Assert.AreEqual("https://microsoft.com/link", shown.VerificationUri);
        // 5s, 5s, then +5s after slow_down
        CollectionAssert.AreEqual(new[] { 5.0, 5.0, 10.0, 10.0 }, waits.Select(w => w.TotalSeconds).ToArray());
    }

    [TestMethod]
    [DataRow("""{"error":"authorization_declined"}""", SignInProblem.Denied)]
    [DataRow("""{"error":"expired_token"}""", SignInProblem.TimedOut)]
    [DataRow("""{"error":"bad_verification_code"}""", SignInProblem.Refused)]
    public async Task Code_sign_in_problems(string reply, SignInProblem expected)
    {
        using var http = new HttpClient(DeviceCodeServer(reply));
        SignInResult result = await new MicrosoftSignIn(http, Test.Endpoints, new NoBrowser(), Test.NoDelay())
            .SignInWithCodeAsync(_ => { }, CancellationToken.None);
        Assert.AreEqual(expected, result.Problem);
    }

    [TestMethod]
    public async Task No_connection_is_reported_plainly()
    {
        using var http = new HttpClient(new FakeHttp((_, _) => throw new HttpRequestException("offline")));
        SignInResult result = await new MicrosoftSignIn(http, Test.Endpoints, new NoBrowser(), Test.NoDelay())
            .SignInWithCodeAsync(_ => { }, CancellationToken.None);
        Assert.AreEqual(SignInProblem.NoConnection, result.Problem);
    }

    [TestMethod]
    public void Query_parsing_decodes_values()
    {
        var q = LoopbackListener.ParseQuery("code=a%2Fb&state=x+y&empty=&flag");
        Assert.AreEqual("a/b", q["code"]);
        Assert.AreEqual("x y", q["state"]);
        Assert.AreEqual("", q["empty"]);
        Assert.AreEqual("", q["flag"]);
    }
}
