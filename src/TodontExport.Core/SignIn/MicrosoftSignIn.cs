using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using TodontExport.Core.Platform;

namespace TodontExport.Core.SignIn;

/// <summary>
/// Signs in to a personal Microsoft account as a public client (no secret), asking only for
/// read access to To Do. Tokens are returned to the caller and never stored anywhere.
/// </summary>
public sealed class MicrosoftSignIn : ISignIn
{
    public static readonly TimeSpan BrowserTimeout = TimeSpan.FromMinutes(5);

    private readonly HttpClient http;
    private readonly ServiceEndpoints endpoints;
    private readonly IBrowserLauncher browser;
    private readonly Func<TimeSpan, CancellationToken, Task> delay;

    /// <param name="delay">Waits between device-code checks; tests pass a fast fake.</param>
    public MicrosoftSignIn(
        HttpClient http,
        ServiceEndpoints endpoints,
        IBrowserLauncher browser,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        this.http = http;
        this.endpoints = endpoints;
        this.browser = browser;
        this.delay = delay ?? ((t, ct) => Task.Delay(t, ct));
    }

    public async Task<SignInResult> SignInWithBrowserAsync(CancellationToken cancellationToken)
    {
        string verifier = Pkce.NewVerifier();
        string state = Pkce.NewState();

        LoopbackListener listener;
        try
        {
            listener = LoopbackListener.Start();
        }
        catch (SocketException e)
        {
            return SignInResult.Failure(SignInProblem.BrowserUnavailable, "local listener: " + e.SocketErrorCode);
        }

        using (listener)
        {
            string redirect = listener.RedirectUri;
            string url = $"{endpoints.LoginBase}/authorize"
                + $"?client_id={ServiceEndpoints.ClientId}"
                + "&response_type=code&response_mode=query"
                + $"&redirect_uri={Uri.EscapeDataString(redirect)}"
                + $"&scope={Uri.EscapeDataString(ServiceEndpoints.Scope)}"
                + $"&state={state}"
                + $"&code_challenge={Pkce.ChallengeFor(verifier)}&code_challenge_method=S256"
                + "&prompt=select_account";

            if (!browser.TryOpen(url))
            {
                return SignInResult.Failure(SignInProblem.BrowserUnavailable, "browser could not be opened");
            }

            IReadOnlyDictionary<string, string> reply;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(BrowserTimeout);
                try
                {
                    reply = await listener.WaitForReplyAsync(
                        q => q.GetValueOrDefault("state") == state && q.ContainsKey("code"),
                        timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return cancellationToken.IsCancellationRequested
                        ? SignInResult.Failure(SignInProblem.Canceled)
                        : SignInResult.Failure(SignInProblem.TimedOut, "no reply from the browser");
                }
            }

            if (reply.TryGetValue("error", out string? error))
            {
                return SignInResult.Failure(
                    error == "access_denied" ? SignInProblem.Denied : SignInProblem.Refused,
                    error + ": " + reply.GetValueOrDefault("error_description"));
            }
            if (reply.GetValueOrDefault("state") != state || !reply.TryGetValue("code", out string? code))
            {
                return SignInResult.Failure(SignInProblem.Refused, "reply did not match this sign-in (state)");
            }

            return await RedeemAsync(
                new Dictionary<string, string>
                {
                    ["grant_type"] = "authorization_code",
                    ["client_id"] = ServiceEndpoints.ClientId,
                    ["code"] = code,
                    ["redirect_uri"] = redirect,
                    ["code_verifier"] = verifier,
                    ["scope"] = ServiceEndpoints.Scope,
                },
                cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<SignInResult> SignInWithCodeAsync(Action<DeviceCodeInfo> onCodeReady, CancellationToken cancellationToken)
    {
        JsonObject? dc;
        try
        {
            dc = await PostFormAsync("devicecode", new Dictionary<string, string>
            {
                ["client_id"] = ServiceEndpoints.ClientId,
                ["scope"] = ServiceEndpoints.Scope,
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return SignInResult.Failure(SignInProblem.Canceled);
        }
        catch (Exception e) when (IsConnectionProblem(e, cancellationToken))
        {
            return SignInResult.Failure(SignInProblem.NoConnection, e.GetType().Name);
        }

        string? deviceCode = Str(dc?["device_code"]);
        string? userCode = Str(dc?["user_code"]);
        string? uri = Str(dc?["verification_uri"]);
        if (deviceCode is null || userCode is null || uri is null)
        {
            return SignInResult.Failure(SignInProblem.Refused, Describe(dc));
        }

        var expiresIn = TimeSpan.FromSeconds(Int(dc?["expires_in"]) ?? 900);
        var interval = TimeSpan.FromSeconds(Math.Max(1, Int(dc?["interval"]) ?? 5));
        onCodeReady(new DeviceCodeInfo(uri, userCode, expiresIn));

        var waited = TimeSpan.Zero;
        int connectionProblems = 0;
        while (true)
        {
            try
            {
                await delay(interval, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return SignInResult.Failure(SignInProblem.Canceled);
            }
            waited += interval;
            if (waited > expiresIn)
            {
                return SignInResult.Failure(SignInProblem.TimedOut, "code expired");
            }

            JsonObject? t;
            try
            {
                t = await PostFormAsync("token", new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                    ["client_id"] = ServiceEndpoints.ClientId,
                    ["device_code"] = deviceCode,
                }, cancellationToken).ConfigureAwait(false);
                connectionProblems = 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return SignInResult.Failure(SignInProblem.Canceled);
            }
            catch (Exception e) when (IsConnectionProblem(e, cancellationToken))
            {
                if (++connectionProblems >= 3)
                {
                    return SignInResult.Failure(SignInProblem.NoConnection, e.GetType().Name);
                }
                continue;
            }

            if (Str(t?["access_token"]) is string token)
            {
                return SignInResult.Success(token);
            }
            switch (Str(t?["error"]))
            {
                case "authorization_pending":
                    continue;
                case "slow_down":
                    interval += TimeSpan.FromSeconds(5);
                    continue;
                case "authorization_declined":
                    return SignInResult.Failure(SignInProblem.Denied, Describe(t));
                case "expired_token":
                    return SignInResult.Failure(SignInProblem.TimedOut, Describe(t));
                default:
                    return SignInResult.Failure(SignInProblem.Refused, Describe(t));
            }
        }
    }

    private async Task<SignInResult> RedeemAsync(Dictionary<string, string> form, CancellationToken cancellationToken)
    {
        try
        {
            JsonObject? t = await PostFormAsync("token", form, cancellationToken).ConfigureAwait(false);
            return Str(t?["access_token"]) is string token
                ? SignInResult.Success(token)
                : SignInResult.Failure(SignInProblem.Refused, Describe(t));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return SignInResult.Failure(SignInProblem.Canceled);
        }
        catch (Exception e) when (IsConnectionProblem(e, cancellationToken))
        {
            return SignInResult.Failure(SignInProblem.NoConnection, e.GetType().Name);
        }
    }

    private async Task<JsonObject?> PostFormAsync(string endpoint, Dictionary<string, string> fields, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(fields);
        using HttpResponseMessage response = await http
            .PostAsync($"{endpoints.LoginBase}/{endpoint}", content, cancellationToken).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonNode.Parse(body) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsConnectionProblem(Exception e, CancellationToken cancellationToken) =>
        e is HttpRequestException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested);

    private static string Describe(JsonObject? reply) =>
        reply is null ? "no readable reply" : $"{Str(reply["error"])}: {Str(reply["error_description"])}";

    internal static string? Str(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    internal static int? Int(JsonNode? node)
    {
        if (node is not JsonValue v)
        {
            return null;
        }
        if (v.TryGetValue(out int i))
        {
            return i;
        }
        return v.TryGetValue(out string? s) && int.TryParse(s, out int parsed) ? parsed : null;
    }
}
