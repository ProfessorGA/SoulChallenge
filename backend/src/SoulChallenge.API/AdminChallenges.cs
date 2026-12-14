using Microsoft.EntityFrameworkCore;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed record ChallengeInput(string ParticipantName, string? Title, Guid? TemplateId, int? QuestionCount,
    int? QuestionSeconds, int InvitationHours = 24, int? RevealSeconds = null, bool Adaptive = true, string BankVersion = BankVersions.V3);
public sealed record ChallengeRow(Guid Id, string ParticipantName, string? Title, Stage Status, DateTimeOffset CreatedAt,
    DateTimeOffset LastActivity, DateTimeOffset? StartedAt, DateTimeOffset? SubmittedAt, DateTimeOffset InvitationExpiresAt,
    DateTimeOffset? LastSeen, bool Online, int QuestionCount, int QuestionSeconds, int RevealSeconds, int Position,
    bool Consented, ReportStatus? ReportStatus, bool DeletionRequested, string BankVersion);
public sealed record AnswerView(Guid Id, int Position, string Code, int Version, Category Category, string Text,
    DateTimeOffset PresentedAt, DateTimeOffset Deadline, ResponseStatus Status, string[] Answer,
    string? Malayalam = null, string[]? MalayalamAnswer = null);

public sealed class AdminChallenges(Store db, TimeProvider clock, IConfiguration config, LiveEvents live, QuestionBankService bank,
    AiAnalysisService ai)
{
    public async Task<IResult> Create(ChallengeInput input, CancellationToken ct)
    {
        var settings = await db.Settings.SingleAsync(ct);
        var v3 = input.BankVersion == BankVersions.V3;
        var count = input.QuestionCount ?? (v3 ? AdaptiveAssessmentEngine.Length : settings.DefaultQuestionCount);
        var seconds = input.QuestionSeconds ?? (v3 ? 30 : settings.DefaultQuestionSeconds);
        var reveal = input.RevealSeconds ?? settings.DefaultRevealDurationSeconds;
        if (string.IsNullOrWhiteSpace(input.ParticipantName) || input.ParticipantName.Length > 80 || input.Title?.Length > 120 ||
            (v3 ? count != AdaptiveAssessmentEngine.Length : count is < 5 or > 25) ||
            seconds is < 30 or > 180 || reveal is < 15 or > 600 || input.InvitationHours is < 1 or > 168 ||
            input.BankVersion is not (BankVersions.V1 or BankVersions.V2 or BankVersions.V3))
            throw new FlowError("Enter a display name and settings within the supported limits.", 400);
        var templateId = input.TemplateId ?? Bootstrap.DefaultTemplate;
        if (!await db.Templates.AnyAsync(x => x.Id == templateId && x.Active, ct))
            throw new FlowError("Select an active questionnaire template.", 400);
        await bank.Validate(input.BankVersion, count, ct);
        var now = clock.GetUtcNow();
        var token = Secrets.Generate();
        var c = new Challenge
        {
            ParticipantName = input.ParticipantName.Trim(), Title = input.Title?.Trim(), TemplateId = templateId,
            CreatedAt = now, LastActivity = now, InvitationHash = Secrets.Hash(token), InvitationExpiresAt = now.AddHours(input.InvitationHours),
            QuestionCount = count, QuestionSeconds = seconds, RevealSeconds = reveal, Adaptive = input.Adaptive, BankVersion = input.BankVersion
        };
        db.Challenges.Add(c);
        db.Log(now, "ChallengeCreated", c.Id);
        await db.SaveChangesAsync(ct);
        await live.Publish(c.Id, "SessionStateChanged");
        return Results.Created($"/api/v1/admin/challenges/{c.Id}", new { c.Id, invitationUrl = Invitation(token), c.InvitationExpiresAt, c.Status, c.BankVersion });
    }

    private string Invitation(string token) => (config["Application:FrontendBaseUrl"] ?? "http://localhost:4200").TrimEnd('/') + "/join#" + token;

    private IQueryable<ChallengeRow> Rows(IQueryable<Challenge> source)
    {
        var now = clock.GetUtcNow();
        return source.Select(c => new ChallengeRow(c.Id, c.ParticipantName, c.Title, c.Status, c.CreatedAt, c.LastActivity,
            c.StartedAt, c.SubmittedAt, c.InvitationExpiresAt, db.Sessions.Where(s => s.ChallengeId == c.Id).Select(s => (DateTimeOffset?)s.LastSeen).FirstOrDefault(),
            db.Sessions.Any(s => s.ChallengeId == c.Id && s.OnlineUntil > now && s.ExpiresAt > now),
            c.QuestionCount, c.QuestionSeconds, c.RevealSeconds, db.Presented.Count(q => q.ChallengeId == c.Id),
            db.Consents.Any(s => s.ChallengeId == c.Id && s.Participate) && c.Status != Stage.Withdrawn,
            db.Reports.Where(r => r.ChallengeId == c.Id).Select(r => (ReportStatus?)r.Status).FirstOrDefault(),
            db.Deletions.Any(d => d.ChallengeId == c.Id), c.BankVersion));
    }

    public async Task<IResult> List(string? search, Stage? status, string? sort, int? page, int? size, CancellationToken ct)
    {
        var query = db.Challenges.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            if (term.Length > 100) throw new FlowError("Shorten the search term.", 400);
            if (Guid.TryParse(term, out var id)) query = query.Where(x => x.Id == id);
            else query = query.Where(x => x.ParticipantName.ToLower().Contains(term) || (x.Title != null && x.Title.ToLower().Contains(term)));
        }
        if (status is not null) query = query.Where(x => x.Status == status);
        var total = await query.CountAsync(ct);
        var number = Math.Clamp(page ?? 1, 1, 100_000);
        var length = Math.Clamp(size ?? 20, 5, 100);
        query = sort switch
        {
            "name" => query.OrderBy(x => x.ParticipantName).ThenBy(x => x.Id),
            "oldest" => query.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id),
            "activity" => query.OrderByDescending(x => x.LastActivity).ThenBy(x => x.Id),
            _ => query.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
        };
        var items = await Rows(query.Skip((number - 1) * length).Take(length)).ToListAsync(ct);
        return Results.Ok(new { items, total, page = number, size = length });
    }

    public async Task<IResult> Details(Guid id, bool includeLive, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await db.LockChallenge(id, ct) ?? throw new FlowError("Challenge unavailable.", 404);
        var row = await Rows(db.Challenges.Where(x => x.Id == id)).SingleAsync(ct);
        var consent = await db.CurrentConsent(id, ct);
        var history = await db.QuestionsFor(id, ct);
        var reveal = await db.CurrentReveal(id, ct);
        var now = clock.GetUtcNow();
        var canShare = includeLive && consent?.Live == true && c.Status is Stage.InProgress or Stage.Submitted or Stage.Analysing or Stage.AnalysisCompleted or Stage.Completed;
        var current = history.LastOrDefault(x => x.Status == ResponseStatus.Presented);
        return Results.Ok(new
        {
            challenge = row, consent = consent is null ? null : ParticipantFlow.Info(consent), progress = ParticipantFlow.Progress(history),
            serverTime = now, elapsedSeconds = c.StartedAt is { } start ? (int)((c.SubmittedAt ?? now) - start).TotalSeconds : 0,
            currentDeadline = c.TimingMode == TimingMode.Untimed ? null : current?.Deadline,
            currentQuestion = canShare && current is not null ? ParticipantFlow.Public(current, c.TimingMode) : null,
            preliminary = canShare ? c.PreliminarySummary : null, c.Language, c.TimingMode,
            preliminaryAi = canShare && consent?.Ai == true ? c.PreliminaryAi : null,
            ai = includeLive ? await ai.Status(consent?.Ai == true, ct) : null,
            answers = canShare ? history.Select(View).ToArray() : [],
            reveal = RevealInfo(reveal, now), c.Adaptive, c.TemplateId
        });
    }

    public async Task<IResult> Dashboard(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var byStatus = await db.Challenges.GroupBy(c => c.Status).Select(g => new { status = g.Key, count = g.Count() }).ToListAsync(ct);
        var banks = await db.Challenges.GroupBy(c => c.BankVersion).OrderBy(g => g.Key)
            .Select(g => new { bankVersion = g.Key, count = g.Count() }).ToListAsync(ct);
        var online = await db.Sessions.CountAsync(s => s.OnlineUntil > now && s.ExpiresAt > now, ct);
        var recentFrom = now.UtcDateTime.Date.AddDays(-6);
        var recent = await db.Challenges.Where(c => c.CreatedAt >= recentFrom).Select(c => new { c.CreatedAt, c.SubmittedAt }).ToListAsync(ct);
        var awaiting = await db.Reports.CountAsync(r => r.Status == ReportStatus.AwaitingReview, ct);
        var completion = await db.Challenges.Where(c => c.SubmittedAt != null && c.StartedAt != null)
            .Select(c => (double?)(c.SubmittedAt!.Value - c.StartedAt!.Value).TotalSeconds).AverageAsync(ct);
        var coverage = await db.Presented.Where(x => x.Status != ResponseStatus.Presented).GroupBy(q => q.Status)
            .Select(g => new { status = g.Key, count = g.Count() }).ToListAsync(ct);
        int Count(Stage stage) => byStatus.FirstOrDefault(x => x.status == stage)?.count ?? 0;
        var total = byStatus.Sum(x => x.count);
        var submitted = Count(Stage.Submitted) + Count(Stage.Analysing) + Count(Stage.AnalysisCompleted) + Count(Stage.Completed);
        return Results.Ok(new
        {
            total, waiting = Count(Stage.WaitingForParticipant), online, active = Count(Stage.InProgress),
            submitted, awaitingReview = awaiting, completed = Count(Stage.Completed), expired = Count(Stage.Expired),
            averageSeconds = completion, completionRate = total == 0 ? 0 : 100.0 * submitted / total,
            distribution = byStatus, coverage, banks,
            daily = Enumerable.Range(0, 7).Select(i => new { date = recentFrom.AddDays(i).ToString("yyyy-MM-dd"),
                count = recent.Count(x => x.CreatedAt.UtcDateTime.Date == recentFrom.AddDays(i)) })
        });
    }

    public async Task<IResult> Update(Guid id, string action, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await db.LockChallenge(id, ct) ?? throw new FlowError("Challenge unavailable.", 404);
        var now = clock.GetUtcNow();
        string? link = null;
        var eventName = "SessionStateChanged";
        switch (action)
        {
            case "invite":
                if (c.Status is not (Stage.WaitingForParticipant or Stage.Expired)) throw ParticipantFlow.Conflict();
                var token = Secrets.Generate();
                c.InvitationHash = Secrets.Hash(token);
                if (c.InvitationExpiresAt <= now) c.InvitationExpiresAt = now.AddHours(24);
                c.Status = Stage.WaitingForParticipant;
                link = Invitation(token);
                break;
            case "cancel":
                if (c.Status is not (Stage.WaitingForParticipant or Stage.Joined or Stage.ConsentAccepted or Stage.InProgress))
                    throw ParticipantFlow.Conflict();
                c.Status = Stage.Cancelled;
                eventName = "ChallengeCancelled";
                c.InvitationHash = null;
                break;
            case "expire":
                if (c.Status != Stage.WaitingForParticipant) throw ParticipantFlow.Conflict();
                c.Status = Stage.Expired;
                c.InvitationHash = null;
                c.InvitationExpiresAt = now;
                break;
            case "archive":
                if (c.Status is not (Stage.Completed or Stage.Withdrawn or Stage.Cancelled or Stage.Expired))
                    throw ParticipantFlow.Conflict();
                c.Status = Stage.Archived;
                c.InvitationHash = null;
                if (await db.CurrentReveal(id, ct) is { } active && active.IsActive(now)) active.RevokedAt = now;
                break;
            case "delete":
                db.Challenges.Remove(c);
                break;
            default: throw new FlowError("Action unavailable.", 404);
        }
        if (action != "delete") ParticipantFlow.Touch(c, now);
        db.Log(now, "Challenge:" + action, action == "delete" ? null : id);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await live.Publish(id, eventName);
        return action == "delete" ? Results.NoContent() : Results.Ok(new { invitationUrl = link, c.Status, c.InvitationExpiresAt });
    }

    public static AnswerView View(ChallengeQuestion q)
    {
        var definition = q.Snapshot.Definition;
        var options = q.Selected.Select(id => definition.Options.Single(o => o.Id == id)).ToArray();
        return new(q.Id, q.Position, q.Snapshot.Code, q.Snapshot.Version, definition.Category, definition.Text,
            q.PresentedAt, q.Deadline, q.Status, options.Select(o => o.Text).ToArray(),
            definition.V3?.Malayalam, definition.V3 is null ? null : options.Select(o => o.Malayalam!).ToArray());
    }

    public static object RevealInfo(ResultRevealSession? r, DateTimeOffset now) =>
        new { active = r?.IsActive(now) == true, r?.StartsAt, r?.ExpiresAt, r?.RevokedAt, serverTime = now };
}
