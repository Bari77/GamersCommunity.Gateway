using Gateway.Abstractions;
using Gateway.Security;

namespace Gateway.Tests.Support;

public sealed class FakeGoogleTokenVerifier : IGoogleTokenVerifier
{
    public const string ValidCredential = "google-id-token";

    public Task<GoogleIdentity?> VerifyAsync(string credential) =>
        Task.FromResult(credential == ValidCredential ? new GoogleIdentity("g-1", "player@gmail.test", true) : null);
}
