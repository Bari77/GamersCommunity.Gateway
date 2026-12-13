namespace Gateway.Models;

/// <param name="Credential">ID token given by the Google button.</param>
/// <param name="Password">Password of the existing account, when the player links it to Google.</param>
public sealed record GoogleSignInRequest(string? Credential, string? Password);
