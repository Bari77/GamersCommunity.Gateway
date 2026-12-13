using System.Text;

namespace Gateway.Configuration;

/// <summary>
/// Sign-in settings (<c>AppSettings:Auth</c>).
/// </summary>
public sealed class AuthSettings
{
    private const int MinSigningKeyBytes = 32;

    /// <summary>
    /// Secret that signs the access tokens. Outside local development it comes from the
    /// <c>AppSettings__Auth__SigningKey</c> environment variable, never from a committed file.
    /// </summary>
    public string SigningKey { get; set; } = "";

    /// <summary>
    /// OAuth client id of the site. Google sign-in is off while it is empty.
    /// </summary>
    public string GoogleClientId { get; set; } = "";

    /// <summary>
    /// Sends the session cookie over HTTPS only.
    /// </summary>
    public bool SecureCookie { get; set; } = true;

    public bool HasValidSigningKey() => Encoding.UTF8.GetByteCount(SigningKey) >= MinSigningKeyBytes;
}
