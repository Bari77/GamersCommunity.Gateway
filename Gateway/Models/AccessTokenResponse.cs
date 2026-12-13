namespace Gateway.Models;

/// <param name="AccountId">Account the token belongs to.</param>
/// <param name="AccessToken">Bearer token of the API and of the hubs.</param>
/// <param name="ExpiresIn">Seconds before it expires.</param>
public sealed record AccessTokenResponse(Guid AccountId, string AccessToken, int ExpiresIn);
