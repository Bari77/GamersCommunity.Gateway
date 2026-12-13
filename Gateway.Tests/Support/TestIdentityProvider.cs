using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Gateway.Tests.Support;

/// <summary>
/// In-memory OIDC provider: serves a discovery document and a JWKS, and signs real RS256 tokens.
/// The Gateway keeps its production JwtBearer pipeline, only the HTTP backchannel is redirected here.
/// </summary>
public sealed class TestIdentityProvider : HttpMessageHandler
{
    private readonly RsaSecurityKey _key = new(RSA.Create(2048)) { KeyId = "test-key" };

    public TestIdentityProvider(string authority) => Authority = authority;

    public string Authority { get; }

    public string CreateToken(
        string subject = "11111111-2222-3333-4444-555555555555",
        string audience = "gc-front",
        string? issuer = null,
        DateTime? expires = null,
        IDictionary<string, object>? claims = null,
        SecurityKey? signingKey = null)
    {
        var expiry = expires ?? DateTime.UtcNow.AddMinutes(10);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer ?? Authority,
            Audience = audience,
            NotBefore = expiry.AddHours(-1),
            IssuedAt = expiry.AddHours(-1),
            Expires = expiry,
            Subject = new ClaimsIdentity([new Claim("sub", subject)]),
            Claims = claims,
            SigningCredentials = new SigningCredentials(signingKey ?? _key, SecurityAlgorithms.RsaSha256),
        });
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        var body = url switch
        {
            _ when url == $"{Authority}.well-known/openid-configuration" => JsonSerializer.Serialize(new
            {
                issuer = Authority,
                jwks_uri = $"{Authority}jwks/",
                id_token_signing_alg_values_supported = new[] { "RS256" },
            }),
            _ when url == $"{Authority}jwks/" => CreateJwks(),
            _ => null,
        };

        return Task.FromResult(body is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
    }

    private string CreateJwks()
    {
        var rsa = _key.Rsa.ExportParameters(false);
        return JsonSerializer.Serialize(new
        {
            keys = new[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    alg = "RS256",
                    kid = _key.KeyId,
                    n = Base64UrlEncoder.Encode(rsa.Modulus),
                    e = Base64UrlEncoder.Encode(rsa.Exponent),
                },
            },
        });
    }
}
