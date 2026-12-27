using System.Net;
using System.Text;
using TodontExport.Cli;
using TodontExport.Core;
using TodontExport.Core.Platform;
using TodontExport.Core.SignIn;

namespace TodontExport.Tests;

/// <summary>Answers HTTP requests from a function instead of the internet, and records them.</summary>
internal sealed class FakeHttp : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, string, HttpResponseMessage> respond;
    private readonly Lock gate = new();

    public FakeHttp(Func<HttpRequestMessage, string, HttpResponseMessage> respond) => this.respond = respond;

    public List<(HttpMethod Method, string Url, string? Auth, string Body)> Requests { get; } = [];

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        lock (gate)
        {
            Requests.Add((request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
        }
        return respond(request, body);
    }
}

internal static class Test
{
    public static ServiceEndpoints Endpoints { get; } = new("https://login.test/consumers/oauth2/v2.0", "https://graph.test/v1.0");

    public static Func<TimeSpan, CancellationToken, Task> NoDelay(List<TimeSpan>? waits = null) => (t, _) =>
    {
        waits?.Add(t);
        return Task.CompletedTask;
    };

    /// <summary>A ConsoleUi fed with typed lines; output collected in <paramref name="output"/>.</summary>
    public static ConsoleUi Ui(string typed, out StringWriter output, int width = 78)
    {
        output = new StringWriter();
        return new ConsoleUi(new StringReader(typed), TextWriter.Synchronized(output), width);
    }

    /// <summary>Screen text with line wrapping and indentation removed, for "contains" checks.</summary>
    public static string Flat(StringWriter output) =>
        System.Text.RegularExpressions.Regex.Replace(output.ToString(), @"\s+", " ");

    public static Dictionary<string, string> Form(string body) => body
        .Split('&', StringSplitOptions.RemoveEmptyEntries)
        .Select(p => p.Split('=', 2))
        .ToDictionary(kv => Uri.UnescapeDataString(kv[0].Replace('+', ' ')), kv => Uri.UnescapeDataString(kv[1].Replace('+', ' ')));
}

/// <summary>A browser that is never opened (e.g. no desktop).</summary>
internal sealed class NoBrowser : IBrowserLauncher
{
    public bool TryOpen(string url) => false;
}

/// <summary>A pretend browser: when opened, it does what a person + Microsoft would do.</summary>
internal sealed class ScriptedBrowser(Func<string, Task> act) : IBrowserLauncher
{
    public Task? Running { get; private set; }

    public string? OpenedUrl { get; private set; }

    public bool TryOpen(string url)
    {
        OpenedUrl = url;
        Running = Task.Run(() => act(url));
        return true;
    }

    /// <summary>Simulates Microsoft redirecting the browser back to the app with <paramref name="query"/>.</summary>
    public static async Task<string> RedirectAsync(string authorizeUrl, Func<Dictionary<string, string>, string> query)
    {
        var q = Test.Form(new Uri(authorizeUrl).Query.TrimStart('?'));
        using var client = new HttpClient();
        return await client.GetStringAsync(q["redirect_uri"] + "?" + query(q));
    }
}

/// <summary>An ISignIn whose outcomes are scripted, for testing the screens.</summary>
internal sealed class FakeSignIn : ISignIn
{
    public Queue<Func<CancellationToken, Task<SignInResult>>> Browser { get; } = new();

    public Queue<Func<CancellationToken, Task<SignInResult>>> Code { get; } = new();

    public List<string> Calls { get; } = [];

    public Task<SignInResult> SignInWithBrowserAsync(CancellationToken cancellationToken)
    {
        Calls.Add("browser");
        return Browser.Dequeue()(cancellationToken);
    }

    public Task<SignInResult> SignInWithCodeAsync(Action<DeviceCodeInfo> onCodeReady, CancellationToken cancellationToken)
    {
        Calls.Add("code");
        onCodeReady(new DeviceCodeInfo("https://example.test/link", "ABCD-EFGH", TimeSpan.FromMinutes(15)));
        return Code.Dequeue()(cancellationToken);
    }

    /// <summary>A browser sign-in that waits until it is canceled.</summary>
    public static async Task<SignInResult> WaitUntilCanceled(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        catch (OperationCanceledException)
        {
        }
        return SignInResult.Failure(SignInProblem.Canceled);
    }
}
