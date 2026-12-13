using Gateway.Configuration;
using Gateway.Security;
using Microsoft.Extensions.Options;

namespace Gateway.Tests.Security;

public sealed class GoogleTokenVerifierTests
{
    [Theory]
    [InlineData("")]
    [InlineData("client-id")]
    public async Task Refuses_what_google_did_not_sign_for_this_site(string clientId)
    {
        var settings = new AppSettings { Auth = new AuthSettings { GoogleClientId = clientId } };

        Assert.Null(await new GoogleTokenVerifier(Options.Create(settings)).VerifyAsync("not-a-token"));
    }
}
