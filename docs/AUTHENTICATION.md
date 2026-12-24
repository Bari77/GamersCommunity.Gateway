# Authentication

Accounts live in Platform (ASP.NET Identity). The Gateway exposes the sign-in routes and signs the tokens.

| Route                     | Body                                          | Answer                                                   |
| ------------------------- | --------------------------------------------- | -------------------------------------------------------- |
| `POST /api/auth/register` | `{ email, password, birthDate, termsVersion }` | `{ accountId, accessToken, expiresIn }` and the `gc_refresh` cookie |
| `POST /api/auth/login`    | `{ email, password }`                         | same                                                     |
| `POST /api/auth/google`   | `{ credential, password?, birthDate?, termsVersion? }` (Google ID token) | same                                                     |
| `POST /api/auth/refresh`  | none, reads the cookie                        | same, or `204` without a valid session                   |
| `POST /api/auth/logout`   | none, reads the cookie                        | `204`, the session is deleted                            |
| `POST /api/auth/delete`   | `{ password }` or `{ credential }`, signed in | `204`, the account is deleted for good                   |

-   **Access token**: JWT of 15 minutes, sent as `Authorization: Bearer` (or `?access_token=` on `/hubs`). `sub` is the
    account id, the only identity the consumers trust.
-   **Refresh token**: opaque, 30 days after its last use, in an `HttpOnly` and `SameSite=Strict` cookie. Only its hash
    is stored. The front and the Gateway must share the same site (`localhost`, or `*.example.com`).
-   **Google**: when the email already has an account, the answer is `409 GOOGLE_LINK_REQUIRED`. The front sends the same
    credential again with the password of the account, and both are linked.
-   **Age and terms**: Platform creates an account only with a birth date that is old enough (`403 UNDER_AGE`) and the
    terms in force (`400 TERMS_REQUIRED`). It forgets the birth date. A Google sign-in that would create an account
    without them answers `409 SIGNUP_REQUIRED`: the front asks, then sends the same credential again with both.
-   **Deletion**: immediate and final. The account comes from the access token, and the player confirms with their
    password, or with a new Google sign-in when they have none. Platform then tells every game to erase its own data. A
    wrong password answers `403`, because a `401` would send the player to the sign-in page. The email of a banned player
    cannot sign up again while the ban runs (`403 EMAIL_BANNED`).
-   **Rate limit**: every route, hubs included, shares one allowance per account, or per IP address for visitors: 300
    requests at once, then 10 per second (`AppSettings:RateLimit`, keys `Burst` and `RequestsPerSecond`). Beyond it the
    answer is `429 TOO_MANY_REQUESTS` with a `Retry-After` header. An IPv6 address counts as its /64 network.
-   **Brute force**: 20 attempts per minute and per IP address, and 5 wrong passwords lock the account for 5 minutes.
    Behind a reverse proxy that is not on the same host, declare it in `ForwardedHeadersOptions`, or every player shares
    the address of the proxy.

## Settings (`AppSettings:Auth`)

| Key              | Role                                                                                                         |
| ---------------- | ------------------------------------------------------------------------------------------------------------ |
| `SigningKey`     | At least 32 bytes. Required: outside local development, set `AppSettings__Auth__SigningKey`. Never commit it. |
| `GoogleClientId` | OAuth client id, the same as in the front. Google sign-in is refused while it is empty.                      |
| `SecureCookie`   | `true` by default. `false` only for local development over HTTP.                                             |
