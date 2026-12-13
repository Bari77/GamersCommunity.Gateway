namespace Gateway.Security;

public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified);
