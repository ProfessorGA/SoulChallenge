using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using SoulChallenge.API;
using SoulChallenge.Application;
using SoulChallenge.Infrastructure;

var initialize = args.Contains("--initialize", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(arg => arg != "--initialize").ToArray());
var config = builder.Configuration;
if (config["PORT"] is { Length: > 0 } assignedPort)
{
    if (!int.TryParse(assignedPort, out var port) || port is < 1 or > 65535) throw new InvalidOperationException("The assigned PORT is invalid.");
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}
var connection = new NpgsqlConnectionStringBuilder(config.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection."));
connection.MaxPoolSize = Math.Min(connection.MaxPoolSize, 20);
var baseUrl = config["Application:FrontendBaseUrl"] ?? "http://localhost:4200";
var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>()?.Where(x => !string.IsNullOrWhiteSpace(x)).ToArray() ?? [baseUrl];
if (!ValidOrigin(baseUrl, builder.Environment.IsProduction()) || origins.Length == 0 ||
    origins.Any(origin => !ValidOrigin(origin, builder.Environment.IsProduction())) ||
    builder.Environment.IsProduction() && connection.SslMode != SslMode.VerifyFull)
    throw new InvalidOperationException("Use explicit frontend origins and verified PostgreSQL TLS in production.");
var key = AdminAuth.SigningKey(config);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.AspNetCore.Diagnostics.ExceptionHandlerMiddleware", LogLevel.None);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Critical);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Query", LogLevel.Critical);
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Update", LogLevel.Critical);
builder.Logging.AddFilter("System.Net.Http.HttpClient.ai", LogLevel.None);
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 32_768;
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<Store>(options => options.UseNpgsql(connection.ConnectionString,
    sql => sql.MigrationsAssembly(typeof(Store).Assembly.FullName).CommandTimeout(20)));
builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.Password.RequiredLength = 14;
    options.Password.RequiredUniqueChars = 6;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
    .AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<Store>().AddDefaultTokenProviders();
builder.Services.AddAuthentication()
    .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new()
        {
            ValidIssuer = config["Jwt:Issuer"] ?? "SoulChallenge",
            ValidAudience = config["Jwt:Audience"] ?? "SoulChallenge",
            IssuerSigningKey = key, ClockSkew = TimeSpan.FromSeconds(5), RoleClaimType = "role", NameClaimType = "name",
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateIssuerSigningKey = true, ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var raw = Secrets.Header(context.Request);
                if (raw?.Count(c => c == '.') == 2) context.Token = raw;
                else context.NoResult();
                return Task.CompletedTask;
            },
            OnTokenValidated = async context =>
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<Store>();
                var clock = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                var now = clock.GetUtcNow();
                if (context.Principal is null || !Secrets.TryId(context.Principal, JwtRegisteredClaimNames.Sub, out var user) ||
                    !Secrets.TryId(context.Principal, "sid", out var session) ||
                    !await db.RefreshTokens.AnyAsync(t => t.UserId == user && t.SessionId == session && t.ConsumedAt == null &&
                        t.RevokedAt == null && t.ExpiresAt > now, context.HttpContext.RequestAborted))
                    context.Fail("Administrator session expired.");
            }
        };
    })
    .AddScheme<AuthenticationSchemeOptions, ParticipantAuthentication>(Secrets.ParticipantScheme, _ => { });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Admin", p => p.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme).RequireRole(Secrets.Admin))
    .AddPolicy("Participant", p => p.AddAuthenticationSchemes(Secrets.ParticipantScheme).RequireRole(Secrets.Participant))
    .AddPolicy("Live", p => p.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme, Secrets.ParticipantScheme)
        .RequireRole(Secrets.Admin, Secrets.Participant))
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme).RequireRole(Secrets.Admin).Build());
builder.Services.AddCors(options => options.AddDefaultPolicy(p => p.WithOrigins(origins)
    .WithMethods("GET", "POST", "PUT", "DELETE", "OPTIONS")
    .WithHeaders("Authorization", "Content-Type", "X-SignalR-User-Agent", "X-Requested-With")
    .WithExposedHeaders("Content-Disposition")));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.AddPolicy("login", context => PerWindow(context.Connection.RemoteIpAddress, 40));
    options.AddPolicy("join", context => PerWindow(context.Connection.RemoteIpAddress, 100));
    options.AddPolicy("enroll", context => PerWindow(context.Connection.RemoteIpAddress, 20));
    options.AddPolicy("pdf", context => PerWindow(context.User.FindFirstValue("sid"), 10));
});
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 4096;
    options.MaximumParallelInvocationsPerClient = 1;
    options.EnableDetailedErrors = false;
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
});
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddSingleton<IQuestionSelectionService, QuestionSelectionService>();
builder.Services.AddSingleton<AdaptiveQuestionEngine>();
builder.Services.AddSingleton<AdaptiveAssessmentEngine>();
builder.Services.AddSingleton<SoulSummaryGenerationService>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<QuestionBankService>();
builder.Services.AddScoped<QuestionSelectionHistoryService>();
builder.Services.AddSingleton<AssessmentAnalysisService>();
builder.Services.AddSingleton<IAssessmentScoringService>(s => s.GetRequiredService<AssessmentAnalysisService>());
builder.Services.AddSingleton<IResponseConsistencyService>(s => s.GetRequiredService<AssessmentAnalysisService>());
builder.Services.AddSingleton<IAssessmentAnalysisService>(s => s.GetRequiredService<AssessmentAnalysisService>());
builder.Services.AddSingleton<IReportGenerationService, ReportGenerationService>();
builder.Services.AddSingleton<AiAnalysisService>();
builder.Services.AddSingleton<IAiAnalysisService>(services => services.GetRequiredService<AiAnalysisService>());
builder.Services.AddHttpClient("ai", client => client.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
builder.Services.AddSingleton<LiveEvents>();
builder.Services.AddScoped<AdminAuth>();
builder.Services.AddScoped<ParticipantFlow>();
builder.Services.AddScoped<AdminChallenges>();
builder.Services.AddScoped<AdminLibrary>();
builder.Services.AddScoped<AdminReports>();
builder.Services.AddHostedService<WorkflowWorker>();
builder.Services.AddHostedService<AiConnectivityWorker>();

var app = builder.Build();
if (initialize)
{
    await Bootstrap.Initialize(app.Services, config);
    return;
}
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.CacheControl = "no-store, private";
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
    if (app.Environment.IsProduction()) headers.StrictTransportSecurity = "max-age=31536000";
    if (context.Request.Path.StartsWithSegments("/hubs/challenge") &&
        context.Request.Headers.Origin.FirstOrDefault() is { } origin && !origins.Contains(origin, StringComparer.Ordinal))
    {
        context.Response.StatusCode = 403;
        return;
    }
    try { await next(); }
    catch (FlowError error) when (!context.Response.HasStarted)
    { await Results.Problem(error.Message, statusCode: error.StatusCode).ExecuteAsync(context); }
    catch (BadHttpRequestException error) when (!context.Response.HasStarted)
    { await Results.Problem("The request could not be read.", statusCode: error.StatusCode).ExecuteAsync(context); }
    catch (DbUpdateConcurrencyException) when (!context.Response.HasStarted)
    { await Results.Problem("State changed. Refresh and try again.", statusCode: 409).ExecuteAsync(context); }
    catch (Exception error) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
    {
        app.Logger.LogError("API request failed with {ErrorType}.", error.GetType().Name);
        await Results.Problem("The request could not be completed.", statusCode: 500).ExecuteAsync(context);
    }
});
app.UseStatusCodePages();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
if (app.Environment.IsDevelopment()) app.MapOpenApi().RequireAuthorization("Admin");
app.MapHub<ChallengeHub>("/hubs/challenge", options => options.CloseOnAuthenticationExpiration = true)
    .RequireAuthorization("Live");
app.MapGet("/health/live", () => Results.Ok(new { status = "live" })).AllowAnonymous();
app.MapGet("/health/ready", async (Store db, CancellationToken ct) =>
{
    try { if (await db.Settings.AnyAsync(ct)) return Results.Ok(new { status = "ready" }); }
    catch (Exception error) when (error is NpgsqlException or TimeoutException) { }
    return Results.StatusCode(503);
}).AllowAnonymous();
app.MapChallengeApi();
await app.RunAsync();

static RateLimitPartition<string> PerWindow(object? key, int permits) =>
    RateLimitPartition.GetFixedWindowLimiter(key?.ToString() ?? "shared", _ => new()
    { PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });

static bool ValidOrigin(string text, bool production) =>
    Uri.TryCreate(text, UriKind.Absolute, out var u) && u.GetLeftPart(UriPartial.Authority).Equals(text, StringComparison.OrdinalIgnoreCase) &&
    (u.Scheme == Uri.UriSchemeHttps || !production && u.Scheme == Uri.UriSchemeHttp && u.IsLoopback) &&
    string.IsNullOrEmpty(u.UserInfo);

public partial class Program;
