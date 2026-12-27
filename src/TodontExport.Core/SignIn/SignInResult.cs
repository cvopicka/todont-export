namespace TodontExport.Core.SignIn;

/// <summary>Why a sign-in did not succeed, so a front end can explain it in plain words.</summary>
public enum SignInProblem
{
    None,

    /// <summary>The front end stopped it (for example, the person asked for a code instead).</summary>
    Canceled,

    /// <summary>The person clicked Cancel or Deny at Microsoft.</summary>
    Denied,

    TimedOut,

    /// <summary>No browser could be opened here (or the local reply address could not be set up).</summary>
    BrowserUnavailable,

    /// <summary>Microsoft could not be reached.</summary>
    NoConnection,

    /// <summary>Microsoft answered with an error.</summary>
    Refused,
}

public sealed record SignInResult
{
    /// <summary>Kept in memory only. Never written to disk or printed.</summary>
    public string? AccessToken { get; private init; }

    public SignInProblem Problem { get; private init; }

    /// <summary>Technical detail for diagnostics; never shown on screen.</summary>
    public string? Detail { get; private init; }

    public bool Succeeded => AccessToken is not null;

    public static SignInResult Success(string accessToken) => new() { AccessToken = accessToken };

    public static SignInResult Failure(SignInProblem problem, string? detail = null) =>
        new() { Problem = problem, Detail = detail };

    /// <summary>Never includes the token.</summary>
    public override string ToString() => Succeeded ? "SignInResult(success)" : $"SignInResult({Problem}: {Detail})";
}

/// <summary>A sign-in code for the device-code flow, to show to the person.</summary>
public sealed record DeviceCodeInfo(string VerificationUri, string UserCode, TimeSpan ExpiresIn);

/// <summary>Sign-in as seen by a front end. Implemented by <see cref="MicrosoftSignIn"/>.</summary>
public interface ISignIn
{
    /// <summary>Opens the browser and waits for Microsoft's reply on a local address.</summary>
    Task<SignInResult> SignInWithBrowserAsync(CancellationToken cancellationToken);

    /// <summary>Gets a code to type at Microsoft's site, then waits until the person is done.</summary>
    Task<SignInResult> SignInWithCodeAsync(Action<DeviceCodeInfo> onCodeReady, CancellationToken cancellationToken);
}
