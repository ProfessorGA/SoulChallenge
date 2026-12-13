using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed record LoginInput(string Username, string Password, string? Totp);
public sealed record RefreshInput(string RefreshToken);
public sealed record PasswordInput(string CurrentPassword, string NewPassword);
public sealed record TotpInput(string Code);
public sealed record AuthTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, string Username);

public static class Secrets
{
    public const string Admin = "Administrator";
    public const string Participant = "Participant";
    public const string ParticipantScheme = "ParticipantToken";
    public static string Generate() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
    public static string ParticipantToken(Guid id, string recoveryKey, IConfiguration config) => Base64UrlEncoder.Encode(
        HMACSHA256.HashData(AdminAuth.SigningKey(config).Key, Encoding.UTF8.GetBytes($"participant/{id:N}/{recoveryKey}")));
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    public static Guid EnrollmentId(string recoveryKey, IConfiguration config) => new(
        HMACSHA256.HashData(AdminAuth.SigningKey(config).Key, Encoding.UTF8.GetBytes($"enrollment/{recoveryKey}")).AsSpan(0, 16));
    public static bool Valid(string? token) => token is { Length: 43 } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
    public static bool TryId(ClaimsPrincipal principal, string name, out Guid id) => Guid.TryParse(principal.FindFirstValue(name), out id);
    public static string? Header(HttpRequest request)
    {
        var value = request.Headers.Authorization.ToString();
        if (value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return value[7..];
        return request.Path == "/hubs/challenge" ? request.Query["access_token"].FirstOrDefault() : null;
    }
}

public sealed class ParticipantAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, Store db, TimeProvider clock)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var raw = Secrets.Header(Request);
        if (raw is null) return AuthenticateResult.NoResult();
        if (!Secrets.Valid(raw)) return AuthenticateResult.Fail("Invalid participant session.");
        var hash = Secrets.Hash(raw);
        var now = clock.GetUtcNow();
        var id = await db.Sessions.AsNoTracking()
            .Where(x => x.TokenHash == hash && x.ExpiresAt > now)
            .Select(x => (Guid?)x.ChallengeId).SingleOrDefaultAsync(Context.RequestAborted);
        if (id is null) return AuthenticateResult.Fail("Participant session expired.");
        var identity = new ClaimsIdentity([new("challenge", id.Value.ToString()), new(ClaimTypes.Role, Secrets.Participant)], Scheme.Name);
        return AuthenticateResult.Success(new(new ClaimsPrincipal(identity), Scheme.Name));
    }
}

public sealed class AdminAuth(Store db, UserManager<ApplicationUser> users, TimeProvider clock, IConfiguration config)
{
    public async Task<IResult> Login(LoginInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Username) || input.Username.Length > 128 || string.IsNullOrEmpty(input.Password) || input.Password.Length > 256)
            return Results.Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var normalized = users.NormalizeName(input.Username.Trim());
        var user = (await db.Users.FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE "NormalizedUserName" = {normalized} FOR UPDATE""")
            .ToListAsync(ct)).SingleOrDefault();
        if (user is null || await users.IsLockedOutAsync(user) || !await users.IsInRoleAsync(user, Secrets.Admin))
            return Results.Unauthorized();
        var correct = await users.CheckPasswordAsync(user, input.Password);
        if (correct && user.TwoFactorEnabled)
            correct = input.Totp is { Length: 6 } && await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, input.Totp);
        if (!correct)
        {
            await users.AccessFailedAsync(user);
            db.Log(clock.GetUtcNow(), "AdministratorLoginFailed");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Unauthorized();
        }
        await users.ResetAccessFailedCountAsync(user);
        var tokens = Issue(user, Guid.NewGuid(), clock.GetUtcNow().AddHours(8));
        db.Log(clock.GetUtcNow(), "AdministratorLogin");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(tokens);
    }

    public async Task<IResult> Refresh(RefreshInput input, CancellationToken ct)
    {
        if (!Secrets.Valid(input.RefreshToken)) return Results.Unauthorized();
        var hash = Secrets.Hash(input.RefreshToken);
        var userId = await db.RefreshTokens.Where(x => x.Hash == hash).Select(x => (Guid?)x.UserId).SingleOrDefaultAsync(ct);
        if (userId is null) return Results.Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await LockUser(userId.Value, ct);
        var token = await db.RefreshTokens.SingleAsync(x => x.Hash == hash, ct);
        var now = clock.GetUtcNow();
        if (user is null || token.ExpiresAt <= now || token.RevokedAt is not null ||
            await users.IsLockedOutAsync(user) || !await users.IsInRoleAsync(user, Secrets.Admin))
            return Results.Unauthorized();
        if (token.ConsumedAt is not null)
        {
            await Revoke(token.UserId, token.SessionId, ct);
            db.Log(now, "AdministratorRefreshReplay");
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return Results.Unauthorized();
        }
        token.ConsumedAt = now;
        var result = Issue(user, token.SessionId, token.ExpiresAt);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(result);
    }

    public async Task<IResult> Logout(ClaimsPrincipal principal, CancellationToken ct)
    {
        if (!Secrets.TryId(principal, JwtRegisteredClaimNames.Sub, out var id) || !Secrets.TryId(principal, "sid", out var session))
            return Results.Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockUser(id, ct);
        await Revoke(id, session, ct);
        db.Log(clock.GetUtcNow(), "AdministratorLogout");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    public async Task<IResult> ChangePassword(ClaimsPrincipal principal, PasswordInput input, CancellationToken ct)
    {
        if (!Secrets.TryId(principal, JwtRegisteredClaimNames.Sub, out var id))
            return Results.Unauthorized();
        if (string.IsNullOrEmpty(input.CurrentPassword) || input.CurrentPassword.Length > 256 ||
            string.IsNullOrEmpty(input.NewPassword) || input.NewPassword.Length > 256 || input.CurrentPassword == input.NewPassword)
            return Results.Problem("Enter a different password of at most 256 characters.", statusCode: 400);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await LockUser(id, ct);
        if (user is null) return Results.Unauthorized();
        var result = await users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
        if (!result.Succeeded) return Results.Problem(string.Join(" ", result.Errors.Select(x => x.Description)), statusCode: 400);
        await Revoke(id, null, ct);
        db.Log(clock.GetUtcNow(), "AdministratorPasswordChanged");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    public async Task<IResult> Totp(ClaimsPrincipal principal, TotpInput? input, CancellationToken ct)
    {
        if (!Secrets.TryId(principal, JwtRegisteredClaimNames.Sub, out var id)) return Results.Unauthorized();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await LockUser(id, ct);
        if (user is null) return Results.Unauthorized();
        if (input is null)
        {
            if (user.TwoFactorEnabled) return Results.Conflict();
            var key = await users.GetAuthenticatorKeyAsync(user);
            if (key is null)
            {
                await users.ResetAuthenticatorKeyAsync(user);
                key = await users.GetAuthenticatorKeyAsync(user);
            }
            await tx.CommitAsync(ct);
            return Results.Ok(new { key });
        }
        if (input.Code is not { Length: 6 } || !await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, input.Code))
            return Results.Problem("Enter a valid six-digit authenticator code.", statusCode: 400);
        await users.SetTwoFactorEnabledAsync(user, true);
        await Revoke(id, null, ct);
        db.Log(clock.GetUtcNow(), "AdministratorTotpEnabled");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    private async Task<ApplicationUser?> LockUser(Guid id, CancellationToken ct) =>
        (await db.Users.FromSqlInterpolated($"""SELECT * FROM "AspNetUsers" WHERE "Id" = {id} FOR UPDATE""").ToListAsync(ct)).SingleOrDefault();

    private Task Revoke(Guid id, Guid? session, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.RefreshTokens.Where(t => t.UserId == id && (session == null || t.SessionId == session) && t.RevokedAt == null)
            .ExecuteUpdateAsync(t => t.SetProperty(x => x.RevokedAt, now), ct);
    }

    private AuthTokens Issue(ApplicationUser user, Guid session, DateTimeOffset sessionEnd)
    {
        var refresh = Secrets.Generate();
        db.RefreshTokens.Add(new() { Hash = Secrets.Hash(refresh), UserId = user.Id, SessionId = session, ExpiresAt = sessionEnd });
        var now = clock.GetUtcNow();
        var end = now.AddMinutes(5) < sessionEnd ? now.AddMinutes(5) : sessionEnd;
        var jwt = new JwtSecurityToken(config["Jwt:Issuer"] ?? "SoulChallenge", config["Jwt:Audience"] ?? "SoulChallenge",
            [new(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new("sid", session.ToString()), new("role", Secrets.Admin),
                new("name", user.UserName!), new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())],
            now.UtcDateTime, end.UtcDateTime, new SigningCredentials(SigningKey(config), SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(jwt), refresh, end, user.UserName!);
    }

    public static SymmetricSecurityKey SigningKey(IConfiguration config)
    {
        var value = config["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(value) || Encoding.UTF8.GetByteCount(value) < 32)
            throw new InvalidOperationException("Configure Jwt:SigningKey with at least 32 bytes of securely generated material.");
        return new(Encoding.UTF8.GetBytes(value));
    }
}
