using System.Net;
using System.Text.Json;
using GamersCommunity.Core.Enums;
using GamersCommunity.Core.Exceptions;
using GamersCommunity.Core.Rabbit;
using Gateway.Abstractions;
using Gateway.Configuration;
using Gateway.Models;
using Gateway.Security;
using Microsoft.Extensions.Options;

namespace Gateway.Endpoints;

/// <summary>
/// Sign-in routes. Platform owns the accounts; the Gateway signs the access token returned in the body and
/// keeps the refresh token in a cookie that scripts cannot read.
/// </summary>
public static class AuthEndpoints
{
    public const string RefreshCookie = "gc_refresh";

    private const string BasePath = "/api/auth";
    private const string SessionExpired = "SESSION_EXPIRED";

    /// <summary>
    /// Refusals of the <c>Accounts</c> service. Some need a status other than the one the service gives.
    /// </summary>
    private static readonly Dictionary<string, HttpStatusCode> Refusals = new()
    {
        ["INVALID_EMAIL"] = HttpStatusCode.BadRequest,
        ["INVALID_PASSWORD"] = HttpStatusCode.BadRequest,
        ["INVALID_GOOGLE_ACCOUNT"] = HttpStatusCode.BadRequest,
        ["INVALID_CREDENTIALS"] = HttpStatusCode.Unauthorized,
        ["EMAIL_TAKEN"] = HttpStatusCode.Conflict,
        ["GOOGLE_LINK_REQUIRED"] = HttpStatusCode.Conflict,
        ["ACCOUNT_LOCKED"] = HttpStatusCode.TooManyRequests,
        ["EMAIL_BANNED"] = HttpStatusCode.Forbidden,
        ["LAST_ADMIN"] = HttpStatusCode.Conflict,
        ["SIGNUP_REQUIRED"] = HttpStatusCode.Conflict,
        ["UNDER_AGE"] = HttpStatusCode.Forbidden,
        ["TERMS_REQUIRED"] = HttpStatusCode.BadRequest,
        ["BIRTH_DATE_MANDATORY"] = HttpStatusCode.BadRequest,
    };

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(BasePath).AllowAnonymous();

        group.MapPost("/register", (RegisterRequest request, HttpContext http, CancellationToken ct) =>
            OpenSessionAsync(http, "Register", request, ct)).RequireRateLimiting(RateLimitingExtensions.AuthPolicy);

        group.MapPost("/login", (CredentialsRequest request, HttpContext http, CancellationToken ct) =>
            OpenSessionAsync(http, "Login", request, ct)).RequireRateLimiting(RateLimitingExtensions.AuthPolicy);

        group.MapPost("/google", async (
            GoogleSignInRequest request, IGoogleTokenVerifier google, HttpContext http, CancellationToken ct) =>
        {
            var identity = string.IsNullOrEmpty(request.Credential) ? null : await google.VerifyAsync(request.Credential);
            if (identity is null)
                throw new BadRequestException("INVALID_GOOGLE_ACCOUNT", "The Google token was refused.");

            return await OpenSessionAsync(
                http,
                "Google",
                new { identity.Subject, identity.Email, identity.EmailVerified, request.Password, request.BirthDate, request.TermsVersion },
                ct);
        }).RequireRateLimiting(RateLimitingExtensions.AuthPolicy);

        // A visitor without a session is not an error: the front asks at every start.
        group.MapPost("/refresh", async (HttpContext http, CancellationToken ct) =>
        {
            if (http.Request.Cookies[RefreshCookie] is not { Length: > 0 } refreshToken)
                return Results.NoContent();

            try
            {
                return await OpenSessionAsync(http, "Refresh", new { refreshToken }, ct);
            }
            catch (RpcException ex) when (ex.Code == SessionExpired)
            {
                DeleteCookie(http);
                return Results.NoContent();
            }
        });

        group.MapPost("/logout", async (HttpContext http, CancellationToken ct) =>
        {
            if (http.Request.Cookies[RefreshCookie] is { Length: > 0 } refreshToken)
            {
                DeleteCookie(http);
                await CallAccountsAsync(http, "Logout", new { refreshToken }, ct);
            }

            return Results.NoContent();
        });

        // Outside the group, which lets visitors in: only the account of the access token can be deleted.
        app.MapPost($"{BasePath}/delete", DeleteAccountAsync)
            .RequireAuthorization()
            .RequireRateLimiting(RateLimitingExtensions.AuthPolicy);

        return app;
    }

    private static async Task<IResult> DeleteAccountAsync(
        DeleteAccountRequest request, IGoogleTokenVerifier google, HttpContext http, CancellationToken ct)
    {
        string? googleSubject = null;
        if (!string.IsNullOrEmpty(request.Credential))
        {
            googleSubject = (await google.VerifyAsync(request.Credential))?.Subject
                ?? throw new BadRequestException("INVALID_GOOGLE_ACCOUNT", "The Google token was refused.");
        }

        var accountId = http.User.FindFirst("sub")?.Value;
        try
        {
            await CallAccountsAsync(http, "Delete", new { accountId, request.Password, googleSubject }, ct);
        }
        catch (AppException ex) when (ex.Code == "INVALID_CREDENTIALS")
        {
            // The player is signed in: a 401 would send them to the sign-in page.
            throw new ForbiddenException(ex.Code, ex.Message);
        }

        DeleteCookie(http);
        return Results.NoContent();
    }

    private static async Task<IResult> OpenSessionAsync(HttpContext http, string action, object data, CancellationToken ct)
    {
        var answer = await CallAccountsAsync(http, action, data, ct);
        var session = JsonSerializer.Deserialize<AccountSession>(answer, JsonSerializerOptions.Web)!;

        var cookie = CreateCookieOptions(http);
        cookie.Expires = DateTime.SpecifyKind(session.ExpirationDate, DateTimeKind.Utc);
        http.Response.Cookies.Append(RefreshCookie, session.RefreshToken, cookie);

        var tokens = http.RequestServices.GetRequiredService<AccessTokenService>();
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new AccessTokenResponse(
            session.AccountId,
            tokens.Create(session.AccountId, session.Email),
            (int)AccessTokenService.Lifetime.TotalSeconds));
    }

    private static async Task<string> CallAccountsAsync(HttpContext http, string action, object data, CancellationToken ct)
    {
        var router = http.RequestServices.GetRequiredService<IGatewayRouter>();
        var rpc = http.RequestServices.GetRequiredService<IRabbitRpcClient>();
        var message = new BusMessage
        {
            Type = BusServiceTypeEnum.DATA,
            Resource = "Accounts",
            Action = action,
            Data = JsonSerializer.Serialize(data, JsonSerializerOptions.Web),
        };

        try
        {
            return await rpc.CallAsync(
                router.ResolveQueue("platform")!, JsonSerializer.Serialize(message, JsonSerializerOptions.Web), ct);
        }
        catch (RpcException ex) when (Refusals.TryGetValue(ex.Code, out var status))
        {
            throw new AppException(status, ex.Code, ex.Message);
        }
    }

    private static void DeleteCookie(HttpContext http) =>
        http.Response.Cookies.Delete(RefreshCookie, CreateCookieOptions(http));

    private static CookieOptions CreateCookieOptions(HttpContext http) => new()
    {
        HttpOnly = true,
        Secure = http.RequestServices.GetRequiredService<IOptions<AppSettings>>().Value.Auth.SecureCookie,
        SameSite = SameSiteMode.Strict,
        Path = BasePath,
    };
}
