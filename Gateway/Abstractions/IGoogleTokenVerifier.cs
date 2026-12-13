using Gateway.Security;

namespace Gateway.Abstractions;

public interface IGoogleTokenVerifier
{
    /// <summary>
    /// Reads the ID token given by the Google button.
    /// </summary>
    /// <returns>The identity, or null when the token is not valid for this site.</returns>
    Task<GoogleIdentity?> VerifyAsync(string credential);
}
