namespace Gateway.Models;

/// <param name="Email">Email of the new account.</param>
/// <param name="Password">Password of the new account.</param>
/// <param name="BirthDate">Platform checks the minimum age with it and does not keep it.</param>
/// <param name="TermsVersion">Terms the player accepted.</param>
public sealed record RegisterRequest(string? Email, string? Password, DateOnly? BirthDate, int? TermsVersion);
