namespace Gateway.Models;

/// <summary>
/// Confirms the deletion of the signed-in account with one of the two.
/// </summary>
/// <param name="Password">Password of the account.</param>
/// <param name="Credential">ID token given by the Google button, for an account without a password.</param>
public sealed record DeleteAccountRequest(string? Password, string? Credential);
