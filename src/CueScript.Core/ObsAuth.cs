using System.Security.Cryptography;
using System.Text;

namespace CueScript;

/// <summary>
/// obs-websocket v5 authentication string, as specified in the official protocol:
/// base64(sha256(base64(sha256(password + salt)) + challenge)).
/// </summary>
public static class ObsAuth
{
    /// <summary>
    /// The password, salt, and challenge from the official protocol's "Creating an authentication string"
    /// guide and Hello example.
    /// </summary>
    public const string ProtocolExamplePassword = "supersecretpassword";

    public const string ProtocolExampleSalt = "lM1GncleQOaCu9lT1yeUZhFYnqhsLLP1G5lAGo3ixaI=";

    public const string ProtocolExampleChallenge = "+IxH4CnCiqpX1rM9scsNynZzbOe4KhDeYcTNS3PDaeY=";

    /// <summary>
    /// The authentication string produced by the documented algorithm for
    /// <see cref="ProtocolExamplePassword"/>, <see cref="ProtocolExampleSalt"/>,
    /// and <see cref="ProtocolExampleChallenge"/>.
    /// The Identify example in the same document uses a different illustrative string
    /// and is not a computed result of this triple.
    /// </summary>
    public const string ProtocolExampleAuthentication = "1Ct943GAT+6YQUUX47Ia/ncufilbe6+oD6lY+5kaCu4=";

    public static string CreateAuthenticationString(string password, string salt, string challenge)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentNullException.ThrowIfNull(challenge);

        var secret = Base64Sha256Utf8(password + salt);
        return Base64Sha256Utf8(secret + challenge);
    }

    private static string Base64Sha256Utf8(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var hash = SHA256.HashData(bytes);
        return Convert.ToBase64String(hash);
    }
}
