using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Gateway.Tests.Support;

/// <summary>
/// Signs access tokens like the Gateway does, with every part open to tampering.
/// </summary>
public static class TestTokens
{
    public const string SigningKey = "test-signing-key-of-at-least-32-bytes";
    public const string Issuer = "gamerscommunity";

    public static string Create(
        string subject = "11111111-2222-3333-4444-555555555555",
        string email = "player@example.test",
        string audience = Issuer,
        string issuer = Issuer,
        DateTime? expires = null,
        string signingKey = SigningKey)
    {
        var expiry = expires ?? DateTime.UtcNow.AddMinutes(10);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            NotBefore = expiry.AddHours(-1),
            IssuedAt = expiry.AddHours(-1),
            Expires = expiry,
            Subject = new ClaimsIdentity([new Claim("sub", subject), new Claim("email", email)]),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), SecurityAlgorithms.HmacSha256),
        });
    }
}
