# Security

V3 language changes are authenticated and locked to the participant's challenge. The one-time timer allowance applies only to the still-active presentation. Live responses and preliminary synthesis use current explicit sharing consent, with separate AI consent for any external preview. A V3 reveal grant carries the immutable approval revision and its original expiration.

ASP.NET Core Identity enforces password requirements and account lockout. Public administrator registration is absent. Login requests are rate-limited. Optional TOTP uses an authenticator key and requires a valid setup code. Password and TOTP changes revoke prior administrator sessions.

Administrator access JWTs last at most five minutes. A tab-scoped rotating refresh credential lasts up to eight hours and is hashed in PostgreSQL. Reuse of a consumed refresh credential revokes its session family. Participant credentials are hashed and scoped to one challenge for 24 hours. Invitation hashes are checked for expiry and single-client recovery. Newly issued URLs keep the token in the browser fragment, which is omitted from HTTP requests. The older path-based join route remains supported for direct navigation.

REST requests are cookie-free and explicitly authorize with bearer credentials. Access tokens stay in memory. Refresh and participant credentials are stored in sessionStorage for same-tab refresh. This works across separate Vercel and Render origins without third-party cookies. Site script integrity and CSP are important because page scripts can read sessionStorage. Duplicating a tab can copy its refresh credential and trigger replay protection.

The backend requires a configured frontend HTTPS origin and verified PostgreSQL TLS in production. CORS and the SignalR Origin check require exact configured origins. Render terminates HTTPS. Vercel serves production CSP, no-referrer, HSTS and framing protections. SignalR uses WebSocket query authentication as required by the browser client. The application avoids logging it. Review host log settings before launch. Existing administrator WebSockets carry metadata only and close at token expiration, with a five-minute maximum JWT lifetime. REST verifies token revocation on every authenticated request.

All writes use parameterized EF Core expressions or interpolated SQL parameters. Answer mutation, withdrawal, report review and result grants are serialized by challenge. Private views use explicit DTOs, no-store responses and scoped queries. Backend warnings use error types without participant content. Audit records retain operational events without answers, secrets or notes.

See [testing](TESTING.md) for evidence and [known limitations](KNOWN_LIMITATIONS.md) for deployment gates.
