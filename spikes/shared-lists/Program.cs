// Spike: does Microsoft Graph return To Do lists that are shared with me, and can Tasks.Read
// read their tasks? Also checks whether $filter (skip completed) works together with $expand.
//
// Read-only: only GET requests to Graph. Tokens stay in memory and are never printed or saved.
//
//   dotnet run --project spikes/shared-lists                 (browser sign-in)
//   dotnet run --project spikes/shared-lists -- --device-code  (sign in with a code instead)
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

const string ClientId = "bc19afd4-7354-4ccd-a969-3043aabebeac";
const string Login = "https://login.microsoftonline.com/consumers/oauth2/v2.0";
const string Scope = "https://graph.microsoft.com/Tasks.Read";
const string Graph = "https://graph.microsoft.com/v1.0";

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

Console.WriteLine();
Console.WriteLine("ToDon't Export - shared-list test");
Console.WriteLine("This test can only READ your To Do lists. It cannot change or delete anything.");
Console.WriteLine();

string? token = null;
if (!args.Contains("--device-code"))
{
    token = await BrowserSignIn(http);
    if (token is null)
    {
        Console.WriteLine("Browser sign-in did not work. Trying sign-in with a code instead.");
    }
}
token ??= await DeviceCodeSignIn(http);
if (token is null)
{
    Console.WriteLine("Sign-in did not complete. Nothing was read.");
    return 1;
}
Console.WriteLine("Signed in. Reading your lists...");
Console.WriteLine();

// ---- all lists
var lists = new List<JsonObject>();
string? next = $"{Graph}/me/todo/lists";
while (next is not null)
{
    var (status, page) = await Get(next);
    if (page is null)
    {
        Console.WriteLine($"Could not read your lists (HTTP {(int)status}).");
        return 1;
    }
    foreach (var v in page["value"]!.AsArray())
    {
        lists.Add(v!.AsObject());
    }
    next = page["@odata.nextLink"]?.GetValue<string>();
}

// ---- per list: can we read tasks? does $filter + $expand work?
var rows = new List<string>();
for (int i = 0; i < lists.Count; i++)
{
    var list = lists[i];
    string lid = Uri.EscapeDataString(list["id"]!.GetValue<string>());
    string owner = Flag(list["isOwner"]);
    string shared = Flag(list["isShared"]);
    string wellKnown = list["wellknownListName"]?.ToString() ?? "-";

    var (st1, plain) = await Get($"{Graph}/me/todo/lists/{lid}/tasks?$top=5");
    string readable = plain is null ? $"NO (HTTP {(int)st1})" : $"yes ({plain["value"]!.AsArray().Count} on first page of 5)";

    string filter = Uri.EscapeDataString("status ne 'completed'");
    var (st2, filtered) = await Get($"{Graph}/me/todo/lists/{lid}/tasks?$filter={filter}&$expand=checklistItems,linkedResources&$top=5");
    var (st3, expanded) = await Get($"{Graph}/me/todo/lists/{lid}/tasks?$expand=checklistItems,linkedResources&$top=5");
    var (st4, expandedQuoted) = await Get($"{Graph}/me/todo/lists/{lid}/tasks?$expand=checklistItems,linkedResources&$filter={filter}&$top=5");
    string filterExpand = $"expand only: {StepsReport(st3, expanded)} | filter then expand: {StepsReport(st2, filtered)} | expand then filter: {StepsReport(st4, expandedQuoted)}";

    // Compare $expand with fetching steps/links one task at a time, on the first 10 tasks.
    var (st5, sample) = await Get($"{Graph}/me/todo/lists/{lid}/tasks?$expand=checklistItems,linkedResources&$top=10");
    if (sample is not null)
    {
        int n = 0, perTaskStepTasks = 0, perTaskSteps = 0, perTaskLinks = 0;
        int expStepKeys = 0, expStepTasks = 0, expSteps = 0, expLinks = 0, mismatches = 0;
        foreach (var t in sample["value"]!.AsArray())
        {
            n++;
            string tid = Uri.EscapeDataString(t!["id"]!.GetValue<string>());
            var (_, ps) = await Get($"{Graph}/me/todo/lists/{lid}/tasks/{tid}/checklistItems");
            var (_, pl) = await Get($"{Graph}/me/todo/lists/{lid}/tasks/{tid}/linkedResources");
            int s = ps?["value"]?.AsArray().Count ?? -1;
            int l = pl?["value"]?.AsArray().Count ?? -1;
            if (s > 0) { perTaskStepTasks++; perTaskSteps += s; }
            if (l > 0) { perTaskLinks += l; }
            var es = t["checklistItems"] as JsonArray;
            var el = t["linkedResources"] as JsonArray;
            if (es is not null) { expStepKeys++; }
            if (es is { Count: > 0 }) { expStepTasks++; expSteps += es.Count; }
            expLinks += el?.Count ?? 0;
            if ((es?.Count ?? 0) != Math.Max(s, 0)) { mismatches++; }
        }
        filterExpand += $"\n           sample of {n}: ONE-BY-ONE {perTaskStepTasks} tasks have steps ({perTaskSteps} steps), {perTaskLinks} links"
            + $" | EXPAND steps key on {expStepKeys}/{n}, {expStepTasks} tasks with steps ({expSteps} steps), {expLinks} links | step-count mismatches: {mismatches}";
    }
    else
    {
        filterExpand += $"\n           sample: refused (HTTP {(int)st5})";
    }

    bool sharedWithMe = list["isOwner"] is JsonNode o && !o.GetValue<bool>();
    rows.Add($"  List {i + 1,2}: shared with me: {(sharedWithMe ? "YES" : "no ")} | isOwner={owner} isShared={shared} wellknown={wellKnown} | tasks readable: {readable} | filter+expand: {filterExpand}");
}
token = null; // drop the token

Console.WriteLine("List names (for you only, no need to paste these):");
for (int i = 0; i < lists.Count; i++)
{
    Console.WriteLine($"  List {i + 1,2} = {lists[i]["displayName"]}");
}
Console.WriteLine();
Console.WriteLine("===== Paste everything below this line to Claude (no list names in it) =====");
Console.WriteLine($"  Lists returned: {lists.Count}");
rows.ForEach(Console.WriteLine);
Console.WriteLine("===== end =====");
return 0;

// ------------------------------------------------------------------ helpers

static string Flag(JsonNode? n) => n is null ? "missing" : n.GetValue<bool>() ? "true" : "false";

// "n tasks, steps key on a/n, links key on b/n, completed c" for one response page.
static string StepsReport(HttpStatusCode status, JsonObject? page)
{
    if (page is null)
    {
        return $"refused (HTTP {(int)status})";
    }
    var items = page["value"]!.AsArray();
    int steps = items.Count(t => t?["checklistItems"] is JsonArray);
    int links = items.Count(t => t?["linkedResources"] is JsonArray);
    int completed = items.Count(t => t?["status"]?.ToString() == "completed");
    return $"{items.Count} tasks, steps {steps}/{items.Count}, links {links}/{items.Count}, completed {completed}";
}

async Task<(HttpStatusCode, JsonObject?)> Get(string url)
{
    for (int attempt = 1; attempt <= 5; attempt++)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new("Bearer", token);
        req.Headers.Accept.ParseAdd("application/json");
        using var res = await http.SendAsync(req);
        if ((int)res.StatusCode == 429 || (int)res.StatusCode >= 500)
        {
            var wait = res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, attempt)));
            Console.WriteLine($"  (Microsoft asked us to slow down; waiting {wait.TotalSeconds:0}s)");
            await Task.Delay(wait);
            continue;
        }
        string body = await res.Content.ReadAsStringAsync();
        return (res.StatusCode, res.IsSuccessStatusCode ? JsonNode.Parse(body) as JsonObject : null);
    }
    return (HttpStatusCode.TooManyRequests, null);
}

static async Task<string?> BrowserSignIn(HttpClient http)
{
    string verifier = B64Url(RandomNumberGenerator.GetBytes(32));
    string challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    string state = B64Url(RandomNumberGenerator.GetBytes(16));

    int port;
    var probe = new TcpListener(IPAddress.Loopback, 0);
    probe.Start();
    port = ((IPEndPoint)probe.LocalEndpoint).Port;
    probe.Stop();

    string redirect = $"http://localhost:{port}/";
    using var listener = new HttpListener();
    listener.Prefixes.Add(redirect);
    try
    {
        listener.Start();
    }
    catch (Exception)
    {
        return null;
    }

    string url = $"{Login}/authorize?client_id={ClientId}&response_type=code&response_mode=query"
        + $"&redirect_uri={Uri.EscapeDataString(redirect)}&scope={Uri.EscapeDataString(Scope)}"
        + $"&state={state}&code_challenge={challenge}&code_challenge_method=S256&prompt=select_account";

    Console.WriteLine("Your browser will open so you can sign in to Microsoft.");
    Console.WriteLine("If it does not open, copy this address into your browser:");
    Console.WriteLine(url);
    Console.WriteLine();
    try
    {
        OpenBrowser(url);
    }
    catch (Exception)
    {
        Console.WriteLine("(Could not open the browser automatically.)");
    }

    var deadline = DateTime.UtcNow.AddMinutes(5);
    while (DateTime.UtcNow < deadline)
    {
        var getContext = listener.GetContextAsync();
        if (await Task.WhenAny(getContext, Task.Delay(deadline - DateTime.UtcNow)) != getContext)
        {
            break;
        }
        var ctx = await getContext;
        var q = System.Web.HttpUtility.ParseQueryString(ctx.Request.Url?.Query ?? "");
        string? code = q["code"], error = q["error"];
        if (code is null && error is null)
        {
            ctx.Response.StatusCode = 404; // e.g. favicon requests
            ctx.Response.Close();
            continue;
        }
        bool ok = code is not null && q["state"] == state;
        byte[] page = Encoding.UTF8.GetBytes(ok
            ? "<!doctype html><meta charset=utf-8><title>Signed in</title><h2>You are signed in.</h2><p>You can close this tab and go back to the ToDon't Export window.</p>"
            : "<!doctype html><meta charset=utf-8><title>Not signed in</title><h2>Sign-in did not finish.</h2><p>Go back to the ToDon't Export window.</p>");
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.OutputStream.WriteAsync(page);
        ctx.Response.Close();
        if (!ok)
        {
            Console.WriteLine($"Sign-in was not completed ({error ?? "unexpected reply"}).");
            return null;
        }
        var t = await Form(http, $"{Login}/token", new()
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = ClientId,
            ["code"] = code!,
            ["redirect_uri"] = redirect,
            ["code_verifier"] = verifier,
            ["scope"] = Scope,
        });
        if (t?["access_token"] is JsonNode at)
        {
            return at.GetValue<string>();
        }
        Console.WriteLine($"Microsoft did not accept the sign-in ({t?["error"]}: {t?["error_description"]}).");
        return null;
    }
    Console.WriteLine("Sign-in timed out after 5 minutes.");
    return null;
}

static async Task<string?> DeviceCodeSignIn(HttpClient http)
{
    var dc = await Form(http, $"{Login}/devicecode", new() { ["client_id"] = ClientId, ["scope"] = Scope });
    if (dc?["device_code"] is null)
    {
        Console.WriteLine($"Microsoft refused the sign-in request ({dc?["error"]}: {dc?["error_description"]}).");
        return null;
    }
    Console.WriteLine($"  1. Open:  {dc["verification_uri"]}");
    Console.WriteLine($"  2. Enter: {dc["user_code"]}");
    Console.WriteLine("  3. Sign in and approve read-only access.");
    Console.WriteLine("Waiting for you to finish...");
    int interval = dc["interval"]?.GetValue<int>() ?? 5;
    var deadline = DateTime.UtcNow.AddSeconds(dc["expires_in"]?.GetValue<int>() ?? 900);
    while (DateTime.UtcNow < deadline)
    {
        await Task.Delay(TimeSpan.FromSeconds(interval));
        var t = await Form(http, $"{Login}/token", new()
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
            ["client_id"] = ClientId,
            ["device_code"] = dc["device_code"]!.GetValue<string>(),
        });
        if (t?["access_token"] is JsonNode at)
        {
            return at.GetValue<string>();
        }
        string? e = t?["error"]?.GetValue<string>();
        if (e == "authorization_pending")
        {
            continue;
        }
        if (e == "slow_down")
        {
            interval += 5;
            continue;
        }
        Console.WriteLine($"Sign-in did not complete ({e}).");
        return null;
    }
    return null;
}

// Open the default browser without letting the browser's own log output into our window.
static void OpenBrowser(string url)
{
    if (OperatingSystem.IsWindows())
    {
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        return;
    }
    var psi = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open")
    {
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
    };
    psi.ArgumentList.Add(url);
    var p = Process.Start(psi)!;
    p.OutputDataReceived += (_, _) => { };
    p.ErrorDataReceived += (_, _) => { };
    p.BeginOutputReadLine();
    p.BeginErrorReadLine();
}

static async Task<JsonObject?> Form(HttpClient http, string url, Dictionary<string, string> fields)
{
    using var res = await http.PostAsync(url, new FormUrlEncodedContent(fields));
    return JsonNode.Parse(await res.Content.ReadAsStringAsync()) as JsonObject;
}

static string B64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
