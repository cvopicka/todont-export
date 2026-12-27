using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace TodontExport.Core.SignIn;

/// <summary>PKCE (RFC 7636) values and the anti-forgery "state" for the browser sign-in.</summary>
internal static class Pkce
{
    public static string NewVerifier() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static string ChallengeFor(string verifier) =>
        Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static string NewState() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
}
