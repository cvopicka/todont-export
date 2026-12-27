using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TodontExport.Core.Graph;

/// <summary>A Graph request that failed for good. The message is technical, for export.json only.</summary>
public sealed class GraphException : Exception
{
    public GraphException(int status, string message, Exception? inner = null)
        : base(message, inner)
    {
        Status = status;
    }

    /// <summary>HTTP status, or 0 when Microsoft could not be reached at all.</summary>
    public int Status { get; }

    /// <summary>Items a paged read collected before it failed.</summary>
    public IReadOnlyList<JsonObject> Partial { get; init; } = [];
}

/// <summary>
/// Read-only access to Microsoft Graph: GET requests only. Retries politely when Microsoft asks
/// us to slow down, and asks the front end to sign in again when the one-hour sign-in runs out.
/// </summary>
public sealed class GraphReader
{
    public const int MaxAttempts = 8;
    private static readonly TimeSpan MaxWait = TimeSpan.FromMinutes(5);

    private readonly HttpClient http;
    private readonly ServiceEndpoints endpoints;
    private readonly Func<CancellationToken, Task<string?>> signInAgain;
    private readonly Action<TimeSpan>? onWaiting;
    private readonly Func<CancellationToken, Task<bool>>? onConnectionLost;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;
    private string accessToken;

    /// <param name="signInAgain">Called when Microsoft says the sign-in expired; returns a new token, or null to give up.</param>
    /// <param name="onWaiting">Told how long we wait when Microsoft asks us to slow down.</param>
    /// <param name="onConnectionLost">
    /// Called when Microsoft cannot be reached several times in a row. Return true to try again
    /// (e.g. after the person fixed the Wi-Fi), false to give up on this request.
    /// </param>
    /// <param name="delay">Waits between retries; tests pass a fast fake.</param>
    public GraphReader(
        HttpClient http,
        ServiceEndpoints endpoints,
        string accessToken,
        Func<CancellationToken, Task<string?>> signInAgain,
        Action<TimeSpan>? onWaiting = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Func<CancellationToken, Task<bool>>? onConnectionLost = null)
    {
        this.http = http;
        this.endpoints = endpoints;
        this.accessToken = accessToken;
        this.signInAgain = signInAgain;
        this.onWaiting = onWaiting;
        this.onConnectionLost = onConnectionLost;
        this.delay = delay ?? ((t, ct) => Task.Delay(t, ct));
    }

    /// <summary>GETs one Graph resource. <paramref name="pathOrUrl"/> is relative to the Graph base, or a Graph nextLink.</summary>
    public async Task<JsonObject> GetAsync(string pathOrUrl, CancellationToken cancellationToken)
    {
        string url = Resolve(pathOrUrl);
        bool signedInAgain = false;
        int connectionFailures = 0;
        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                request.Headers.Accept.ParseAdd("application/json");
                response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                connectionFailures++;
                if (onConnectionLost is not null && connectionFailures >= 3)
                {
                    if (!await onConnectionLost(cancellationToken).ConfigureAwait(false))
                    {
                        throw new GraphException(0, $"Could not reach Microsoft Graph ({e.GetType().Name}) for {PathOf(url)}", e);
                    }
                    connectionFailures = 0;
                    attempt = 0; // a fresh start after the person fixed the connection
                    continue;
                }
                if (attempt == MaxAttempts)
                {
                    throw new GraphException(0, $"Could not reach Microsoft Graph ({e.GetType().Name}) for {PathOf(url)}", e);
                }
                await delay(Backoff(attempt), cancellationToken).ConfigureAwait(false);
                continue;
            }

            using (response)
            {
                int status = (int)response.StatusCode;
                string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                if (status == 200)
                {
                    try
                    {
                        return JsonNode.Parse(body) as JsonObject
                            ?? throw new GraphException(200, $"Reply was not a JSON object for {PathOf(url)}");
                    }
                    catch (JsonException e)
                    {
                        throw new GraphException(200, $"Reply was not valid JSON for {PathOf(url)}", e);
                    }
                }
                if (status == 401 && !signedInAgain)
                {
                    // Microsoft also answers 401 when one item is simply not allowed (e.g. files
                    // attached to a list someone else shared). Only ask the person to sign in
                    // again when a simple request fails too, i.e. the sign-in really expired.
                    if (await SignInStillWorksAsync(cancellationToken).ConfigureAwait(false))
                    {
                        throw new GraphException(401, Describe(status, body, response, url, signedInAgain) + " (sign-in still valid: not allowed)");
                    }
                    signedInAgain = true;
                    accessToken = await signInAgain(cancellationToken).ConfigureAwait(false)
                        ?? throw new GraphException(401, $"Sign-in expired and was not renewed, for {PathOf(url)}");
                    attempt--;
                    continue;
                }
                if (status is 429 or 500 or 502 or 503 or 504)
                {
                    await WaitAsync(RetryAfter(response) ?? Backoff(attempt), cancellationToken).ConfigureAwait(false);
                    continue;
                }
                throw new GraphException(status, Describe(status, body, response, url, signedInAgain));
            }
        }
        throw new GraphException(429, $"Gave up after {MaxAttempts} attempts (Microsoft kept asking us to slow down) for {PathOf(url)}");
    }

    /// <summary>
    /// GETs every page of a collection (following @odata.nextLink) and returns all items, detached
    /// from their page so they can be placed into other JSON documents.
    /// </summary>
    /// <param name="onProgress">Told the number of items read so far, after each page.</param>
    public async Task<List<JsonObject>> GetAllAsync(string path, CancellationToken cancellationToken, Action<int>? onProgress = null)
    {
        var items = new List<JsonObject>();
        string? next = path;
        while (next is not null)
        {
            JsonObject page;
            try
            {
                page = await GetAsync(next, cancellationToken).ConfigureAwait(false);
            }
            catch (GraphException e)
            {
                throw new GraphException(e.Status, e.Message, e) { Partial = items };
            }
            if (page["value"] is JsonArray values)
            {
                List<JsonNode?> onPage = [.. values];
                values.Clear(); // detach the items from this page
                items.AddRange(onPage.OfType<JsonObject>());
            }
            onProgress?.Invoke(items.Count);
            next = page["@odata.nextLink"] is JsonValue link && link.TryGetValue(out string? s) ? s : null;
        }
        return items;
    }

    /// <summary>One small request to see whether the current sign-in still works.</summary>
    private async Task<bool> SignInStillWorksAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoints.GraphBase + "/me/todo/lists?$top=1");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            request.Headers.Accept.ParseAdd("application/json");
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return false;
        }
    }

    /// <summary>
    /// Builds the full URL. Absolute URLs (nextLinks) must point at Microsoft Graph, so the sign-in
    /// token is never sent anywhere else.
    /// </summary>
    private string Resolve(string pathOrUrl)
    {
        if (pathOrUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || pathOrUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            if (!pathOrUrl.StartsWith(endpoints.GraphBase + "/", StringComparison.Ordinal))
            {
                throw new GraphException(0, "Refused to follow a link that does not point at Microsoft Graph");
            }
            return pathOrUrl;
        }
        return endpoints.GraphBase + "/" + pathOrUrl.TrimStart('/');
    }

    private async Task WaitAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        onWaiting?.Invoke(wait);
        await delay(wait, cancellationToken).ConfigureAwait(false);
    }

    private static TimeSpan Backoff(int attempt) => TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, attempt)));

    private static TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        RetryConditionHeaderValue? retry = response.Headers.RetryAfter;
        TimeSpan? wait = retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow);
        if (wait is null || wait <= TimeSpan.Zero)
        {
            return null;
        }
        return wait > MaxWait ? MaxWait : wait;
    }

    private string Describe(int status, string body, HttpResponseMessage response, string url, bool signedInAgain)
    {
        string detail = "";
        string? requestId = response.Headers.TryGetValues("request-id", out var ids) ? ids.FirstOrDefault() : null;
        try
        {
            if (JsonNode.Parse(body) is JsonObject o && o["error"] is JsonObject error)
            {
                detail = $"{error["code"]}: {error["message"]}".Trim(' ', ':');
                requestId = error["innerError"]?["request-id"]?.ToString() ?? requestId;
            }
        }
        catch (JsonException)
        {
            detail = body.Length > 200 ? body[..200] : body;
        }
        return $"Microsoft Graph said {status}"
            + (signedInAgain ? " (after signing in again)" : "")
            + (detail.Length > 0 ? " - " + detail : "")
            + (requestId is not null ? $" [request-id {requestId}]" : "")
            + " for " + PathOf(url);
    }

    /// <summary>The URL without the host, for messages.</summary>
    private string PathOf(string url) =>
        url.StartsWith(endpoints.GraphBase, StringComparison.Ordinal) ? url[endpoints.GraphBase.Length..] : url;
}
