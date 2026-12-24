namespace Gateway.Models;

/// <param name="Credential">ID token given by the Google button.</param>
/// <param name="Password">Password of the existing account, when the player links it to Google.</param>
/// <param name="BirthDate">Asked when this sign-in creates the account. Platform checks it and does not keep it.</param>
/// <param name="TermsVersion">Terms the player accepted, asked in the same case.</param>
public sealed record GoogleSignInRequest(string? Credential, string? Password, DateOnly? BirthDate, int? TermsVersion);
