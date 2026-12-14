using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed record JoinInput(string InvitationToken, string? RecoveryKey, string Language = "en");
public sealed record EnrollmentInput(string ParticipantName, string RecoveryKey, ConsentInput? Consent, int AccommodationSeconds = 30,
    string Language = "en", TimingMode TimingMode = TimingMode.Standard);
public sealed record ConsentInput(bool Adult, bool Participate, bool ShareSubmitted, bool Live, bool Ai, string Version);
public sealed record PreferenceInput(bool Live, bool Ai);
public sealed record StartInput(int? AccommodationSeconds, TimingMode TimingMode = TimingMode.Standard);
public sealed record LanguageInput(string Language, Guid? QuestionId);
public sealed record AnswerInput(Guid QuestionId, string[]? OptionIds);
public sealed record ConsentInfo(string Version, bool Adult, bool Participate, bool ShareSubmitted, bool Live, bool Ai, DateTimeOffset At);
public sealed record ParticipantQuestion(Guid Id, int Position, string Text, QuestionType Type, int MaxSelections,
    DateTimeOffset PresentedAt, DateTimeOffset Deadline, PublicOption[] Options, string BankVersion,
    string? Malayalam = null, Difficulty? Difficulty = null, bool Timed = true, int TimeSeconds = 30);
public sealed record PublicOption(string Id, string Text, bool Exclusive, string? Malayalam = null);
public sealed record ProgressInfo(int Answered, int Skipped, int TimedOut, int Presented);
public sealed record QuickReflection(Observation[] Highlights);
public sealed record ParticipantState(Guid Id, string ParticipantName, string? Title, Stage Status, long Revision, int QuestionCount,
    int QuestionSeconds, DateTimeOffset ServerTime, ConsentInfo? Consent, ParticipantQuestion? Question,
    ProgressInfo Progress, DateTimeOffset? RevealExpiresAt, bool DeletionRequested, string BankVersion, QuickReflection? QuickReflection,
    string Language = "en", TimingMode TimingMode = TimingMode.Standard, ReportStatus? ReportStatus = null);

public sealed class FlowError(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public sealed class ParticipantFlow(Store db, TimeProvider clock, QuestionBankService bank, QuestionSelectionHistoryService reservations,
    LiveEvents live, IConfiguration config, SoulSummaryGenerationService summaries)
{
    public const string ConsentVersion = "1.0";
    private const string SelfStartedEvent = "ParticipantSelfStarted";

    public async Task<IResult> Enroll(EnrollmentInput input, CancellationToken ct)
    {
        var name = input.ParticipantName?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl))
            throw new FlowError("Enter a display name of up to 80 characters.", 400);
        if (!Secrets.Valid(input.RecoveryKey))
            throw new FlowError("A valid session recovery key is required.", 400);
        if (input.AccommodationSeconds is < 30 or > 180 || !Enum.IsDefined(input.TimingMode))
            throw new FlowError("Choose a response window from 30 to 180 seconds.", 400);
        RequireLanguage(input.Language);
        var consent = RequireConsent(input.Consent);
        var id = Secrets.EnrollmentId(input.RecoveryKey, config);
        var bearer = Secrets.ParticipantToken(id, input.RecoveryKey, config);
        var hash = Secrets.Hash(bearer);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Serialize retries for this enrollment before any challenge or session record exists.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(716291007, {id.GetHashCode()})", ct);
        var now = clock.GetUtcNow();
        if (await db.Sessions.FindAsync([id], ct) is { } existing)
        {
            if (existing.TokenHash != hash || existing.ExpiresAt <= now)
                throw new FlowError("This session has expired. Start a new challenge from home.", 410);
            return Results.Ok(new { token = bearer, id });
        }

        if (!await db.Templates.AnyAsync(x => x.Id == Bootstrap.DefaultTemplate && x.Active, ct))
            throw new FlowError("Self-start challenges are temporarily unavailable.", 409);
        var revealSeconds = await db.Settings.Select(x => x.DefaultRevealDurationSeconds).SingleAsync(ct);
        var challenge = new Challenge
        {
            Id = id, ParticipantName = name, Title = "Self-started reflection", BankVersion = BankVersions.V3,
            Status = Stage.InProgress, TemplateId = Bootstrap.DefaultTemplate, CreatedAt = now, StartedAt = now,
            InvitationExpiresAt = now, QuestionSeconds = input.AccommodationSeconds, RevealSeconds = revealSeconds,
            QuestionCount = AdaptiveAssessmentEngine.Length, Language = input.Language,
            TimingMode = input.TimingMode == TimingMode.Standard && input.AccommodationSeconds > 30 ? TimingMode.Extended : input.TimingMode
        };
        await bank.Pin(challenge, ct);
        Touch(challenge, now);
        db.Challenges.Add(challenge);
        db.Sessions.Add(new() { ChallengeId = id, TokenHash = hash, ExpiresAt = now.AddHours(24), LastSeen = now, OnlineUntil = now.AddSeconds(40) });
        AddConsent(id, now, consent.Live, consent.Ai);
        await Present(challenge, [], clock.GetUtcNow(), ct);
        db.Log(now, SelfStartedEvent, id);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await live.Publish(id, "ChallengeStarted");
        return Results.Ok(new { token = bearer, id });
    }

    public async Task<IResult> Join(JoinInput input, CancellationToken ct)
    {
        RequireLanguage(input.Language);
        if (!Secrets.Valid(input.InvitationToken) || input.RecoveryKey is not null && !Secrets.Valid(input.RecoveryKey))
            throw new FlowError("This invitation is unavailable.", 404);
        var hash = Secrets.Hash(input.InvitationToken);
        var id = await db.Challenges.Where(x => x.InvitationHash == hash).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        if (id is null) throw new FlowError("This invitation is unavailable.", 404);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var challenge = await db.LockChallenge(id.Value, ct);
        var now = clock.GetUtcNow();
        if (challenge is null || challenge.InvitationHash != hash || challenge.InvitationExpiresAt <= now ||
            challenge.Status is Stage.Cancelled or Stage.Archived or Stage.Expired)
            throw new FlowError("This invitation is unavailable or has expired.", 410);
        var token = input.RecoveryKey is { } recovery ? Secrets.ParticipantToken(challenge.Id, recovery, config) : Secrets.Generate();
        if (challenge.Status != Stage.WaitingForParticipant)
        {
            var recovered = input.RecoveryKey is null ? null : await db.Sessions.FindAsync([id.Value], ct);
            if (recovered is null || recovered.ExpiresAt <= now || recovered.TokenHash != Secrets.Hash(token))
                throw new FlowError("This invitation has already been used.", 409);
            return Results.Ok(new { token, id });
        }
        db.Sessions.Add(new() { ChallengeId = id.Value, TokenHash = Secrets.Hash(token), ExpiresAt = now.AddHours(24), LastSeen = now, OnlineUntil = now.AddSeconds(40) });
        challenge.Status = Stage.Joined;
        challenge.Language = input.Language;
        Touch(challenge, now);
        db.Log(now, "InvitationExchanged", challenge.Id);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await live.Publish(challenge.Id, "ParticipantJoined");
        return Results.Ok(new { token, id });
    }

    public Task<ParticipantState> State(Guid id, CancellationToken ct) => Change(id, null, null, null, ct);
    public Task<ParticipantState> Consent(Guid id, ConsentInput input, CancellationToken ct) => Change(id, "ConsentUpdated", (c, _, now, _) =>
    {
        if (c.Status is not (Stage.Joined or Stage.ConsentAccepted)) throw Conflict();
        RequireConsent(input);
        AddConsent(c.Id, now, input.Live, input.Ai);
        c.Status = Stage.ConsentAccepted;
        return Task.CompletedTask;
    }, null, ct);

    public Task<ParticipantState> Preferences(Guid id, PreferenceInput input, CancellationToken ct) => Change(id, "ConsentUpdated", async (c, _, now, token) =>
    {
        var previous = await db.CurrentConsent(id, token);
        if (previous is null || c.Status is Stage.Withdrawn or Stage.Cancelled or Stage.Archived or Stage.Expired) throw Conflict();
        if (c.Status is not (Stage.ConsentAccepted or Stage.InProgress) && ((input.Live && !previous.Live) || (input.Ai && !previous.Ai)))
            throw new FlowError("Optional permissions can only be added before submission.", 409);
        AddConsent(id, now, input.Live, input.Ai);
        if (!input.Live || !input.Ai)
        {
            c.PreliminaryAi = null;
            c.LiveAiDueAt = null;
        }
        if (previous.Ai && !input.Ai && await db.Reports.FindAsync([id], token) is { } report)
        {
            report.Ai = null;
            report.AiModel = null;
        }
    }, null, ct);

    public Task<ParticipantState> Start(Guid id, StartInput input, CancellationToken ct) => Change(id, "ChallengeStarted", async (c, history, now, token) =>
    {
        if (c.Status == Stage.InProgress) return;
        if (c.Status != Stage.ConsentAccepted) throw Conflict();
        if (!Enum.IsDefined(input.TimingMode)) throw new FlowError("Choose a supported timing mode.", 400);
        await bank.Pin(c, token);
        if (input.AccommodationSeconds is { } seconds)
        {
            if (seconds < c.QuestionSeconds || seconds > 180) throw new FlowError("Choose a supported response window.", 400);
            c.QuestionSeconds = seconds;
        }
        if (c.BankVersion == BankVersions.V3)
            c.TimingMode = input.TimingMode == TimingMode.Standard && c.QuestionSeconds > 30 ? TimingMode.Extended : input.TimingMode;
        c.Status = Stage.InProgress;
        c.StartedAt = now;
        await Present(c, history, now, token);
    }, "QuestionPresented", ct);

    public Task<ParticipantState> Language(Guid id, LanguageInput input, CancellationToken ct) =>
        Change(id, "SessionStateChanged", (c, history, now, _) =>
        {
            RequireLanguage(input.Language);
            if (c.Language != input.Language)
            {
                QuestionTimingService.AccommodateLanguage(c, history.LastOrDefault(), input.QuestionId, now);
                c.Language = input.Language;
            }
            return Task.CompletedTask;
        }, null, ct);

    public Task<ParticipantState> Answer(Guid id, AnswerInput input, bool skip, CancellationToken ct) =>
        Change(id, skip ? "ProgressUpdated" : "AnswerSubmitted", async (c, history, now, token) =>
        {
            if (c.Status != Stage.InProgress) throw Conflict();
            var item = history.FirstOrDefault(x => x.Id == input.QuestionId) ?? throw new FlowError("Question unavailable.", 404);
            if (item.Status != ResponseStatus.Presented) return;
            if (!skip && !QuestionRules.ValidAnswer(item.Snapshot.Definition, input.OptionIds))
                throw new FlowError("Choose a valid response before continuing.", 400);
            item.Status = skip ? ResponseStatus.Skipped : ResponseStatus.Answered;
            item.AnsweredAt = now;
            item.Selected = skip ? [] : input.OptionIds!;
            await Present(c, history, now, token);
        }, "QuestionPresented", ct);

    public Task<ParticipantState> Submit(Guid id, CancellationToken ct) => Change(id, "ChallengeSubmitted", async (c, history, now, token) =>
    {
        if (c.SubmittedAt is not null) return;
        if (c.Status != Stage.InProgress || history.Count != c.QuestionCount || history.Any(x => x.Status == ResponseStatus.Presented))
            throw Conflict();
        c.Status = Stage.Submitted;
        c.SubmittedAt = now;
        c.PreliminaryAi = null;
        c.LiveAiDueAt = null;
        if (c.BankVersion != BankVersions.V1)
        {
            var reservation = await db.SelectionHistory.FindAsync([id], token) ?? throw new InvalidOperationException("Question set reservation missing.");
            reservation.CompletedAt = now;
        }
        db.Jobs.Add(new() { ChallengeId = id, AvailableAt = now });
    }, null, ct);

    public Task<ParticipantState> Withdraw(Guid id, CancellationToken ct) => Change(id, "SessionStateChanged", async (c, _, now, token) =>
    {
        if (c.Status == Stage.Withdrawn) return;
        if (c.Status is not (Stage.Joined or Stage.ConsentAccepted or Stage.InProgress)) throw Conflict();
        c.Status = Stage.Withdrawn;
        c.InvitationHash = null;
        db.Consents.Add(new() { ChallengeId = id, At = now, Version = ConsentVersion });
        await db.Presented.Where(x => x.ChallengeId == id).ExecuteDeleteAsync(token);
        await db.SelectionHistory.Where(x => x.ChallengeId == id).ExecuteDeleteAsync(token);
        c.SelectionPool = null;
        c.SelectionSeed = null;
        c.PreliminarySummary = null;
        c.PreliminaryAi = null;
        c.LiveAiDueAt = null;
        db.Log(now, "ParticipantWithdrew", id);
    }, null, ct, clearHistory: true);

    public Task<ParticipantState> RequestDeletion(Guid id, CancellationToken ct) => Change(id, "SessionStateChanged", async (c, _, now, token) =>
    {
        if (await db.Deletions.FindAsync([id], token) is not null) return;
        db.Deletions.Add(new() { ChallengeId = id, RequestedAt = now });
        c.PreliminarySummary = null;
        c.PreliminaryAi = null;
        c.LiveAiDueAt = null;
        if (await db.CurrentConsent(id, token) is { Participate: true }) AddConsent(id, now, false, false);
        if (await db.Reports.FindAsync([id], token) is { } report)
        {
            report.Ai = null;
            report.AiModel = null;
        }
        if (await db.CurrentReveal(id, token) is { } reveal && reveal.IsActive(now)) reveal.RevokedAt = now;
        db.Log(now, "ParticipantRequestedDeletion", c.Id);
    }, "ResultAccessRevoked", ct);

    public async Task<IResult> ResultsView(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var challenge = await db.LockChallenge(id, ct);
        var now = clock.GetUtcNow();
        var reveal = await db.CurrentReveal(id, ct);
        var report = await db.Reports.FindAsync([id], ct);
        if (challenge is null || challenge.Status != Stage.Completed || reveal is null || !reveal.IsActive(now) ||
            report?.Status != ReportStatus.ApprovedForReveal || await db.Deletions.AnyAsync(x => x.ChallengeId == id, ct))
            throw new FlowError("Results are currently private.", 403);
        ReportRevision? revision = null;
        if (challenge.BankVersion == BankVersions.V3)
        {
            if (reveal.ApprovedRevisionId is null || reveal.ApprovedRevisionId != report.ApprovedRevisionId ||
                reveal.ApprovedRevisionId != report.DraftRevisionId)
                throw new FlowError("Results are currently private.", 403);
            revision = await db.ReportRevisions.SingleOrDefaultAsync(x => x.ChallengeId == id && x.Id == reveal.ApprovedRevisionId, ct);
            if (revision is null) throw new FlowError("Results are currently private.", 403);
        }
        var content = AssessmentAnalysisService.ForDisplay(report.Content,
            report.Content.Formats is null ? await db.QuestionsFor(id, ct) : null);
        return Results.Ok(new { serverTime = now, reveal.ExpiresAt, content.Dimensions, content.Observations, content.Comparisons,
            content.Limitation, content.BankVersion, content.Positions, content.Formats, content.SoulSummary, commentary = revision?.Commentary,
            progress = new { content.Answered, content.Skipped, content.TimedOut }, challenge.Language });
    }

    public async Task Expire(Guid id, CancellationToken ct)
    {
        try { await Change(id, null, null, null, ct); }
        catch (FlowError ex) when (ex.StatusCode == 404) { }
    }

    private async Task<ParticipantState> Change(Guid id, string? change, Func<Challenge, List<ChallengeQuestion>, DateTimeOffset, CancellationToken, Task>? operation,
        string? extra, CancellationToken ct, bool clearHistory = false)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await db.LockChallenge(id, ct) ?? throw new FlowError("Challenge unavailable.", 404);
        var now = clock.GetUtcNow();
        var history = await db.QuestionsFor(id, ct);
        var priorQuestion = history.LastOrDefault();
        var timedOut = c.Status == Stage.InProgress && priorQuestion is { Status: ResponseStatus.Presented } && priorQuestion.Deadline <= now;
        if (timedOut)
        {
            priorQuestion!.Status = ResponseStatus.TimedOut;
            await Present(c, history, now, ct);
        }
        if (c.Status == Stage.WaitingForParticipant && c.InvitationExpiresAt <= now)
        {
            c.Status = Stage.Expired;
            c.InvitationHash = null;
            change = "SessionStateChanged";
        }
        if (operation is not null) await operation(c, history, now, ct);
        if (clearHistory) history.Clear();
        if (timedOut || change is not null)
        {
            if (c.BankVersion == BankVersions.V3 && (timedOut || change is "AnswerSubmitted" or "ProgressUpdated") &&
                c.Status == Stage.InProgress && !await db.Deletions.AnyAsync(x => x.ChallengeId == id, ct))
            {
                c.PreliminarySummary = summaries.Generate(history);
                if (change == "AnswerSubmitted" && c.LiveAiClaimedAt is null && c.LiveAiDueAt is null &&
                    config.GetValue<bool>("Ai:AllowExternalProcessing") && history.Count(q => q.Status == ResponseStatus.Answered) >= 12 &&
                    await db.CurrentConsent(id, ct) is { Ai: true, Live: true })
                    c.LiveAiDueAt = now.AddSeconds(8);
            }
            Touch(c, now);
            await db.SaveChangesAsync(ct);
        }
        var consent = await db.CurrentConsent(id, ct);
        var reveal = await db.CurrentReveal(id, ct);
        var deletion = await db.Deletions.AnyAsync(x => x.ChallengeId == id, ct);
        QuickReflection? quick = null;
        if (!deletion && consent is { Participate: true, ShareSubmitted: true } && c.SubmittedAt is not null &&
            c.BankVersion == BankVersions.V2 && c.Status is (Stage.Submitted or Stage.Analysing or Stage.AnalysisCompleted or Stage.Completed) &&
            await db.Audit.AnyAsync(x => x.ChallengeId == id && x.Action == SelfStartedEvent, ct))
        {
            var highlights = history.Where(q => q.Status == ResponseStatus.Answered)
                .OrderByDescending(q => q.Snapshot.Definition.Type == QuestionType.Reflection)
                .DistinctBy(q => q.Snapshot.Definition.Category)
                .Take(3)
                .Select(q => ResponseInterpretationService.Interpret(ResponseInterpretationService.Evidence(q)))
                .ToArray();
            quick = new(highlights);
        }
        var newQuestion = history.LastOrDefault();
        var reportStatus = c.BankVersion == BankVersions.V3 && c.SubmittedAt is not null
            ? await db.Reports.Where(x => x.ChallengeId == id).Select(x => (ReportStatus?)x.Status).SingleOrDefaultAsync(ct) ?? ReportStatus.Pending
            : (ReportStatus?)null;
        var state = new ParticipantState(id, c.ParticipantName, c.Title, c.Status, c.Revision, c.QuestionCount,
            c.QuestionSeconds, now, consent is null ? null : Info(consent),
            c.Status == Stage.InProgress && newQuestion is { Status: ResponseStatus.Presented } ? Public(newQuestion, c.TimingMode) : null,
            Progress(history), reveal?.IsActive(now) == true ? reveal.ExpiresAt : null, deletion, c.BankVersion, quick,
            c.Language, c.TimingMode, reportStatus);
        await tx.CommitAsync(ct);
        if (timedOut) await live.Publish(id, "QuestionTimedOut");
        if (change is not null) await live.Publish(id, change);
        if (newQuestion is not null && newQuestion != priorQuestion) await live.Publish(id, "QuestionPresented");
        if (extra is not null && extra != "QuestionPresented") await live.Publish(id, extra);
        if (timedOut || change is "AnswerSubmitted" or "ProgressUpdated") await live.Publish(id, "ProgressUpdated");
        return state;
    }

    private async Task Present(Challenge c, List<ChallengeQuestion> history, DateTimeOffset now, CancellationToken ct)
    {
        if (history.Count >= c.QuestionCount) return;
        // PostgreSQL timestamps store microseconds. Return the same deadline before and after reload.
        now = now.AddTicks(-(now.Ticks % 10));
        QuestionSnapshot q;
        try { q = await bank.Select(c, history, reservations, now, ct); }
        catch (QuestionConfigurationException error) { throw new FlowError(error.Message, 409); }
        var item = new ChallengeQuestion { ChallengeId = c.Id, Position = history.Count + 1, Snapshot = q, PresentedAt = now,
            Deadline = QuestionTimingService.Deadline(c, q.Definition, now) };
        db.Presented.Add(item);
        history.Add(item);
    }

    private static ConsentInput RequireConsent(ConsentInput? input)
    {
        if (input is not { Version: ConsentVersion, Adult: true, Participate: true, ShareSubmitted: true })
            throw new FlowError("Confirm the current required consent statements before continuing.", 400);
        return input;
    }
    private static void RequireLanguage(string? language)
    {
        if (language is not ("en" or "ml")) throw new FlowError("Choose English or Malayalam.", 400);
    }

    private void AddConsent(Guid id, DateTimeOffset now, bool liveSharing, bool ai) =>
        db.Consents.Add(new() { ChallengeId = id, At = now, Adult = true, Participate = true, ShareSubmitted = true, Version = ConsentVersion, Live = liveSharing, Ai = ai });

    public static Guid Id(ClaimsPrincipal principal) => Secrets.TryId(principal, "challenge", out var id) ? id : throw new FlowError("Session expired.", 401);
    public static ProgressInfo Progress(IReadOnlyList<ChallengeQuestion> list) => new(
        list.Count(x => x.Status == ResponseStatus.Answered), list.Count(x => x.Status == ResponseStatus.Skipped),
        list.Count(x => x.Status == ResponseStatus.TimedOut), list.Count);
    public static ConsentInfo Info(ConsentRevision c) => new(c.Version, c.Adult, c.Participate, c.ShareSubmitted, c.Live, c.Ai, c.At);
    public static ParticipantQuestion Public(ChallengeQuestion q, TimingMode mode)
    {
        var definition = q.Snapshot.Definition;
        var timed = mode != TimingMode.Untimed;
        return new(q.Id, q.Position, definition.Text, definition.Type, definition.MaxSelections, q.PresentedAt, q.Deadline,
            definition.Options.Select(x => new PublicOption(x.Id, x.Text, x.Exclusive, x.Malayalam)).ToArray(), q.Snapshot.BankVersion,
            definition.V3?.Malayalam, definition.Difficulty, timed, timed ? (int)(q.Deadline - q.PresentedAt).TotalSeconds : 0);
    }
    public static FlowError Conflict() => new("That action is unavailable at this stage of the challenge.", 409);
    public static void Touch(Challenge c, DateTimeOffset now) { c.LastActivity = now; c.Revision++; }
}
