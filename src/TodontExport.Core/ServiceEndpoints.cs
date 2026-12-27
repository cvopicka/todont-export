namespace TodontExport.Core;

/// <summary>
/// Where sign-in and Graph requests go. Production values are fixed in code (there is no
/// environment-variable override, so nothing outside the program can redirect the sign-in);
/// tests construct their own instance pointing at a local fake.
/// </summary>
public sealed record ServiceEndpoints(string LoginBase, string GraphBase)
{
    /// <summary>The app's own Entra registration (public, not a secret).</summary>
    public const string ClientId = "bc19afd4-7354-4ccd-a969-3043aabebeac";

    /// <summary>Read-only. Deliberately no offline_access (see CLAUDE.md).</summary>
    public const string Scope = "https://graph.microsoft.com/Tasks.Read";

    public static ServiceEndpoints Production { get; } = new(
        "https://login.microsoftonline.com/consumers/oauth2/v2.0",
        "https://graph.microsoft.com/v1.0");
}
