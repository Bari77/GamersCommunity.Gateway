namespace Gateway.Models;

/// <summary>
/// Session opened by the <c>Accounts</c> service of Platform.
/// </summary>
public sealed record AccountSession(Guid AccountId, string Email, string RefreshToken, DateTime ExpirationDate);
