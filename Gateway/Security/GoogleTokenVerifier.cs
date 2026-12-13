using Gateway.Abstractions;
using Gateway.Configuration;
using Google.Apis.Auth;
using Microsoft.Extensions.Options;

namespace Gateway.Security;

/// <summary>
/// Checks the signature, issuer, expiry and audience of a Google ID token.
/// </summary>
public sealed class GoogleTokenVerifier(IOptions<AppSettings> settings) : IGoogleTokenVerifier
{
    public async Task<GoogleIdentity?> VerifyAsync(string credential)
    {
        var clientId = settings.Value.Auth.GoogleClientId;

        // Without an audience the library would accept the tokens of any other site.
        if (string.IsNullOrWhiteSpace(clientId))
            return null;

        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(
                credential, new GoogleJsonWebSignature.ValidationSettings { Audience = [clientId] });
            return new GoogleIdentity(payload.Subject, payload.Email, payload.EmailVerified);
        }
        catch (InvalidJwtException)
        {
            return null;
        }
    }
}
