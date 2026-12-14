using Microsoft.EntityFrameworkCore;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed record NotesInput(string Text);
public sealed record ReviewInput(bool ApproveForReveal, Guid? RevisionId = null);
public sealed record CommentaryInput(Guid RevisionId, string En, string Ml);
public sealed record RevealInput(int? DurationSeconds);

public sealed class AdminReports(Store db, TimeProvider clock, LiveEvents live, IReportGenerationService generator)
{
    public async Task<IResult> List(int? page, CancellationToken ct)
    {
        var query = db.Reports.AsNoTracking().Join(db.Challenges, r => r.ChallengeId, c => c.Id,
            (r, c) => new { r.Id, r.ChallengeId, r.GeneratedAt, r.Status, c.ParticipantName, c.Title });
        var index = Math.Clamp(page ?? 1, 1, 100_000);
        var items = await query.OrderByDescending(x => x.GeneratedAt).ThenBy(x => x.Id).Skip((index - 1) * 20).Take(20).ToListAsync(ct);
        return Results.Ok(new { items, total = await query.CountAsync(ct), page = index, size = 20 });
    }

    public async Task<IResult> Get(Guid id, bool pdf, CancellationToken ct, string language = "en")
    {
        if (language is not ("en" or "ml")) throw new FlowError("Choose English or Malayalam.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await db.LockChallenge(id, ct) ?? throw Missing();
        var report = await db.Reports.FindAsync([id], ct) ?? throw Missing();
        if ((await db.CurrentConsent(id, ct))?.ShareSubmitted != true || c.SubmittedAt is null)
            throw new FlowError("Submitted answers are private.", 403);
        var questions = await db.QuestionsFor(id, ct);
        var revisions = await db.ReportRevisions.Where(x => x.ChallengeId == id).OrderBy(x => x.At).ToListAsync(ct);
        var reveal = await db.CurrentReveal(id, ct);
        var deletion = await db.Deletions.AnyAsync(x => x.ChallengeId == id, ct);
        await tx.CommitAsync(ct);
        if (pdf)
        {
            var name = $"SoulChallenge_Report_SC-{c.CreatedAt.Year}-{c.Id.ToString("N")[..8]}.pdf";
            return Results.File(generator.Pdf(c, report, questions, revisions, language), "application/pdf", name);
        }
        var content = AssessmentAnalysisService.ForDisplay(report.Content, questions);
        return Results.Ok(new { challenge = new { c.Id, c.ParticipantName, c.Title, c.CreatedAt, c.SubmittedAt, c.RevealSeconds, c.Status, c.BankVersion },
            report = new { report.Id, report.ChallengeId, report.GeneratedAt, report.Status, content, report.Ai, report.AiModel,
                report.DraftRevisionId, report.ApprovedRevisionId },
            questions = questions.Select(AdminChallenges.View), revisions, deletionRequested = deletion,
            reveal = AdminChallenges.RevealInfo(reveal, clock.GetUtcNow()) });
    }

    public async Task<IResult> EditCommentary(Guid id, CommentaryInput input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.En) || input.En.Length > 3000 || !QuestionRules.HasMalayalam(input.Ml, 3000))
            throw new FlowError("Provide English and Malayalam commentary of up to 3,000 characters in each language.", 400);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await db.LockChallenge(id, ct) ?? throw Missing();
        var report = await db.Reports.FindAsync([id], ct) ?? throw Missing();
        if (c.BankVersion != BankVersions.V3 || c.Status == Stage.Archived || report.DraftRevisionId != input.RevisionId ||
            await db.Deletions.AnyAsync(x => x.ChallengeId == id, ct))
            throw new FlowError("Reload the current report revision and try again.", 409);
        var now = clock.GetUtcNow();
        var draft = new ReportRevision { ChallengeId = id, At = now, Status = ReportStatus.AwaitingReview,
            Commentary = new(input.En.Trim(), input.Ml.Trim()), SourceRevisionId = input.RevisionId };
        db.ReportRevisions.Add(draft);
        report.DraftRevisionId = draft.Id;
        report.ApprovedRevisionId = null;
        report.Status = ReportStatus.AwaitingReview;
        c.Status = Stage.AnalysisCompleted;
        var current = await db.CurrentReveal(id, ct);
        if (current?.IsActive(now) == true) current.RevokedAt = now;
        ParticipantFlow.Touch(c, now);
        db.Log(now, "ParticipantCommentaryRevised", id);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await live.Publish(id, "ResultAccessRevoked");
        return Results.Ok(new { revisionId = draft.Id });
    }

    public async Task<IResult> Analyse(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await db.LockChallenge(id, ct) ?? throw Missing();
        if (c.SubmittedAt is null || c.Status == Stage.Archived) throw ParticipantFlow.Conflict();
        if (await db.Reports.AnyAsync(x => x.ChallengeId == id, ct)) return Results.Ok(new { status = "Generated" });
        var job = await db.Jobs.FindAsync([id], ct);
        var now = clock.GetUtcNow();
        if (job is null) db.Jobs.Add(new() { ChallengeId = id, AvailableAt = now });
        else if (job.Status == JobStatus.Pending) job.AvailableAt = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Accepted(value: new { status = "Pending" });
    }

    public async Task<IResult> Review(Guid id, ReviewInput? review, string? note, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await db.LockChallenge(id, ct) ?? throw Missing();
        var r = await db.Reports.FindAsync([id], ct) ?? throw Missing();
        if (c.Status == Stage.Archived) throw ParticipantFlow.Conflict();
        if (review is null && (string.IsNullOrWhiteSpace(note) || note.Length > 3000))
            throw new FlowError("Enter a review note of at most 3,000 characters.", 400);
        var now = clock.GetUtcNow();
        var revoked = false;
        if (review is not null)
        {
            if (c.BankVersion == BankVersions.V3)
            {
                if (r.DraftRevisionId is null || review.RevisionId != r.DraftRevisionId ||
                    await db.Deletions.AnyAsync(x => x.ChallengeId == id, ct))
                    throw new FlowError("Review the current immutable draft revision before approving it.", 409);
                r.ApprovedRevisionId = review.ApproveForReveal ? review.RevisionId : null;
            }
            r.Status = review.ApproveForReveal ? ReportStatus.ApprovedForReveal : ReportStatus.Reviewed;
            c.Status = Stage.Completed;
            if (!review.ApproveForReveal && await db.CurrentReveal(id, ct) is { } grant && grant.IsActive(now))
            {
                grant.RevokedAt = now;
                revoked = true;
            }
        }
        db.ReportRevisions.Add(new() { ChallengeId = id, At = now, Status = r.Status, Note = note?.Trim(), SourceRevisionId = review?.RevisionId });
        db.Log(now, review is null ? "ReportNoteAdded" : "ReportReviewed", id);
        ParticipantFlow.Touch(c, now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await live.Publish(id, revoked ? "ResultAccessRevoked" : "SessionStateChanged");
        return Results.Ok(new { r.Status });
    }

    public async Task<IResult> Reveal(Guid id, string action, RevealInput? input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var c = await db.LockChallenge(id, ct) ?? throw Missing();
        var now = clock.GetUtcNow();
        var grant = await db.CurrentReveal(id, ct);
        if (action == "get") return Results.Ok(AdminChallenges.RevealInfo(grant, now));
        if (action == "issue")
        {
            var seconds = input?.DurationSeconds ?? c.RevealSeconds;
            if (seconds is < 15 or > 600) throw new FlowError("Choose a duration from 15 to 600 seconds.", 400);
            var report = await db.Reports.FindAsync([id], ct);
            if (c.Status != Stage.Completed || report?.Status != ReportStatus.ApprovedForReveal ||
                c.BankVersion == BankVersions.V3 && (report.ApprovedRevisionId is null || report.ApprovedRevisionId != report.DraftRevisionId) ||
                await db.Deletions.AnyAsync(x => x.ChallengeId == id, ct))
                throw new FlowError("Approve the report before opening participant access.", 409);
            if (grant?.IsActive(now) == true) grant.RevokedAt = now;
            grant = new() { ChallengeId = id, StartsAt = now, ExpiresAt = now.AddSeconds(seconds), ApprovedRevisionId = report.ApprovedRevisionId };
            db.Reveals.Add(grant);
        }
        else if (grant?.IsActive(now) == true) grant.RevokedAt = now;
        db.Log(now, action == "issue" ? "ResultsRevealed" : "ResultsRevoked", id);
        ParticipantFlow.Touch(c, now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await live.Publish(id, action == "issue" ? "ResultRevealed" : "ResultAccessRevoked");
        return Results.Ok(AdminChallenges.RevealInfo(grant, now));
    }

    private static FlowError Missing() => new("Report unavailable.", 404);
}
