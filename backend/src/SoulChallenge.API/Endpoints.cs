using System.Security.Claims;
using SoulChallenge.Domain;

namespace SoulChallenge.API;

public static class Endpoints
{
    public static void MapChallengeApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/v1");
        var auth = api.MapGroup("/auth").RequireAuthorization("Admin").WithTags("Authentication");
        auth.MapPost("/login", (LoginInput dto, AdminAuth service, CancellationToken ct) => service.Login(dto, ct)).AllowAnonymous().RequireRateLimiting("login");
        auth.MapPost("/refresh", (RefreshInput dto, AdminAuth service, CancellationToken ct) => service.Refresh(dto, ct)).AllowAnonymous().RequireRateLimiting("login");
        auth.MapPost("/logout", (ClaimsPrincipal user, AdminAuth service, CancellationToken ct) => service.Logout(user, ct));
        auth.MapPost("/change-password", (ClaimsPrincipal user, PasswordInput dto, AdminAuth service, CancellationToken ct) => service.ChangePassword(user, dto, ct));
        auth.MapGet("/me", (ClaimsPrincipal user) => Results.Ok(new { username = user.Identity!.Name }));
        auth.MapPost("/totp/setup", (ClaimsPrincipal user, AdminAuth service, CancellationToken ct) => service.Totp(user, null, ct));
        auth.MapPost("/totp/enable", (ClaimsPrincipal user, TotpInput dto, AdminAuth service, CancellationToken ct) => service.Totp(user, dto, ct)).RequireRateLimiting("login");

        var participant = api.MapGroup("/participant").RequireAuthorization("Participant").WithTags("Participant");
        participant.MapPost("/enroll", (EnrollmentInput dto, ParticipantFlow flow, CancellationToken ct) => flow.Enroll(dto, ct))
            .AllowAnonymous().RequireRateLimiting("enroll");
        participant.MapPost("/join", (JoinInput dto, ParticipantFlow flow, CancellationToken ct) => flow.Join(dto, ct))
            .AllowAnonymous().RequireRateLimiting("join");
        participant.MapGet("/session", (ClaimsPrincipal user, ParticipantFlow flow, CancellationToken ct) => flow.State(ParticipantFlow.Id(user), ct));
        participant.MapGet("/question", async (ClaimsPrincipal user, ParticipantFlow flow, CancellationToken ct) =>
            (await flow.State(ParticipantFlow.Id(user), ct)).Question is { } question ? Results.Ok(question) : Results.NoContent());
        participant.MapPost("/consent", (ClaimsPrincipal user, ConsentInput dto, ParticipantFlow flow, CancellationToken ct) => flow.Consent(ParticipantFlow.Id(user), dto, ct));
        participant.MapPost("/preferences", (ClaimsPrincipal user, PreferenceInput dto, ParticipantFlow flow, CancellationToken ct) => flow.Preferences(ParticipantFlow.Id(user), dto, ct));
        participant.MapPost("/language", (ClaimsPrincipal user, LanguageInput dto, ParticipantFlow flow, CancellationToken ct) => flow.Language(ParticipantFlow.Id(user), dto, ct));
        participant.MapPost("/start", (ClaimsPrincipal user, StartInput dto, ParticipantFlow flow, CancellationToken ct) => flow.Start(ParticipantFlow.Id(user), dto, ct));
        participant.MapPost("/answer", (ClaimsPrincipal user, AnswerInput dto, ParticipantFlow flow, CancellationToken ct) => flow.Answer(ParticipantFlow.Id(user), dto, false, ct));
        participant.MapPost("/skip", (ClaimsPrincipal user, AnswerInput dto, ParticipantFlow flow, CancellationToken ct) => flow.Answer(ParticipantFlow.Id(user), dto, true, ct));
        participant.MapPost("/submit", (ClaimsPrincipal user, ParticipantFlow flow, CancellationToken ct) => flow.Submit(ParticipantFlow.Id(user), ct));
        participant.MapPost("/withdraw", (ClaimsPrincipal user, ParticipantFlow flow, CancellationToken ct) => flow.Withdraw(ParticipantFlow.Id(user), ct));
        participant.MapPost("/deletion-request", (ClaimsPrincipal user, ParticipantFlow flow, CancellationToken ct) => flow.RequestDeletion(ParticipantFlow.Id(user), ct));
        participant.MapGet("/results", (ClaimsPrincipal user, ParticipantFlow flow, CancellationToken ct) => flow.ResultsView(ParticipantFlow.Id(user), ct));

        var admin = api.MapGroup("/admin").RequireAuthorization("Admin");
        admin.MapGet("/dashboard", (AdminChallenges service, CancellationToken ct) => service.Dashboard(ct)).WithTags("Dashboard");
        admin.MapGet("/dashboard/statistics", (AdminChallenges service, CancellationToken ct) => service.Dashboard(ct)).WithTags("Dashboard");
        admin.MapGet("/ai", async (AiAnalysisService ai, CancellationToken ct) => Results.Ok(await ai.Status(null, ct)));
        admin.MapPut("/ai", async (AiControlInput input, AiAnalysisService ai, CancellationToken ct) =>
        {
            await ai.Configure(input.Enabled, input.Provider, ct);
            return Results.Ok(await ai.Status(null, ct));
        });
        admin.MapPost("/ai/test", async (AiAnalysisService ai, CancellationToken ct) =>
            Results.Ok(await ai.Probe(ct))).RequireRateLimiting("pdf");
        var challenges = admin.MapGroup("/challenges").WithTags("Challenges");
        challenges.MapGet("", (string? search, Stage? status, string? sort, int? page, int? size, AdminChallenges service, CancellationToken ct) => service.List(search, status, sort, page, size, ct));
        challenges.MapPost("", (ChallengeInput dto, AdminChallenges service, CancellationToken ct) => service.Create(dto, ct));
        challenges.MapGet("/{id:guid}", (Guid id, AdminChallenges service, CancellationToken ct) => service.Details(id, false, ct));
        challenges.MapGet("/{id:guid}/live", (Guid id, AdminChallenges service, CancellationToken ct) => service.Details(id, true, ct));
        foreach (var action in new[] { "cancel", "archive", "invite", "expire" })
            challenges.MapPost("/{id:guid}/" + action, (Guid id, AdminChallenges service, CancellationToken ct) => service.Update(id, action, ct));
        challenges.MapDelete("/{id:guid}", (Guid id, AdminChallenges service, CancellationToken ct) => service.Update(id, "delete", ct));
        challenges.MapGet("/{id:guid}/reveal", (Guid id, AdminReports service, CancellationToken ct) => service.Reveal(id, "get", null, ct));
        challenges.MapPost("/{id:guid}/reveal", (Guid id, RevealInput dto, AdminReports service, CancellationToken ct) => service.Reveal(id, "issue", dto, ct));
        challenges.MapPost("/{id:guid}/revoke-reveal", (Guid id, AdminReports service, CancellationToken ct) => service.Reveal(id, "revoke", null, ct));

        var questions = admin.MapGroup("/questions").WithTags("Question bank");
        questions.MapGet("", (string? search, Category? category, int? page, string? bankVersion, AdminLibrary service, CancellationToken ct) => service.Questions(search, category, page, bankVersion, ct));
        questions.MapGet("/preview", (Guid? templateId, int? count, string? bankVersion, AdminLibrary service, CancellationToken ct) => service.Preview(templateId, count, bankVersion, ct));
        questions.MapGet("/{code}", (string code, int? version, AdminLibrary service, CancellationToken ct) => service.Question(code, version, ct));
        questions.MapPost("", (QuestionInput dto, AdminLibrary service, CancellationToken ct) => service.SaveQuestion(null, dto, ct));
        questions.MapPut("/{code}", (string code, QuestionInput dto, AdminLibrary service, CancellationToken ct) => service.SaveQuestion(code, dto, ct));
        questions.MapPut("/{code}/translation", (string code, TranslationInput dto, AdminLibrary service, CancellationToken ct) => service.Translation(code, dto, ct));
        questions.MapDelete("/{code}", (string code, AdminLibrary service, CancellationToken ct) => service.Retire(code, ct));

        var reports = admin.MapGroup("/reports").WithTags("Reports");
        reports.MapGet("", (int? page, AdminReports service, CancellationToken ct) => service.List(page, ct));
        reports.MapGet("/{id:guid}", (Guid id, AdminReports service, CancellationToken ct) => service.Get(id, false, ct));
        reports.MapGet("/{id:guid}/pdf", (Guid id, string? language, AdminReports service, CancellationToken ct) => service.Get(id, true, ct, language ?? "en")).RequireRateLimiting("pdf");
        reports.MapPost("/{id:guid}/analyse", (Guid id, AdminReports service, CancellationToken ct) => service.Analyse(id, ct));
        reports.MapPost("/{id:guid}/review", (Guid id, ReviewInput dto, AdminReports service, CancellationToken ct) => service.Review(id, dto, null, ct));
        reports.MapPost("/{id:guid}/commentary", (Guid id, CommentaryInput dto, AdminReports service, CancellationToken ct) => service.EditCommentary(id, dto, ct));
        reports.MapPost("/{id:guid}/notes", (Guid id, NotesInput dto, AdminReports service, CancellationToken ct) => service.Review(id, null, dto.Text, ct));

        admin.MapGet("/templates", (AdminLibrary service, CancellationToken ct) => service.Templates(ct));
        admin.MapPost("/templates", (TemplateInput dto, AdminLibrary service, CancellationToken ct) => service.SaveTemplate(null, dto, ct));
        admin.MapPut("/templates/{id:guid}", (Guid id, TemplateInput dto, AdminLibrary service, CancellationToken ct) => service.SaveTemplate(id, dto, ct));
        admin.MapGet("/settings", (AdminLibrary service, CancellationToken ct) => service.Settings(ct));
        admin.MapPut("/settings", (SettingsInput dto, AdminLibrary service, CancellationToken ct) => service.SaveSettings(dto, ct));
        admin.MapGet("/audit-logs", (int? page, AdminLibrary service, CancellationToken ct) => service.Audit(page, ct));
    }
}

public sealed record AiControlInput(bool Enabled, string? Provider);
