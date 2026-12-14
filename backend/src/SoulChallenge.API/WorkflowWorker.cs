using Microsoft.EntityFrameworkCore;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed class WorkflowWorker(IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<WorkflowWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken ct) => Task.WhenAll(Run(Maintain, ct), Run(TryAnalyse, ct), Run(TryLiveAssistance, ct));

    private async Task Run(Func<CancellationToken, Task> pass, CancellationToken ct)
    {
        using var cadence = new PeriodicTimer(TimeSpan.FromSeconds(2), clock);
        while (await cadence.WaitForNextTickAsync(ct))
        {
            try
            {
                await pass(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("Workflow pass failed with {ErrorType}. The database state is eligible for retry.", ex.GetType().Name); }
        }
    }

    private async Task Maintain(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Store>();
        var now = clock.GetUtcNow();
        var due = await db.Presented.Where(q => q.Status == ResponseStatus.Presented && q.Deadline <= now)
            .Join(db.Challenges.Where(c => c.Status == Stage.InProgress), q => q.ChallengeId, c => c.Id, (q, _) => q.ChallengeId)
            .Concat(db.Challenges.Where(c => c.Status == Stage.WaitingForParticipant && c.InvitationExpiresAt <= now).Select(c => c.Id))
            .Take(30).ToListAsync(ct);
        foreach (var id in due)
        {
            await using var action = scopeFactory.CreateAsyncScope();
            await action.ServiceProvider.GetRequiredService<ParticipantFlow>().Expire(id, ct);
        }
        var live = scope.ServiceProvider.GetRequiredService<LiveEvents>();
        var offline = await db.Sessions.Where(s => s.OnlineUntil <= now).Select(s => s.ChallengeId).Take(30).ToListAsync(ct);
        foreach (var id in offline)
        {
            if (await db.Sessions.Where(x => x.ChallengeId == id && x.OnlineUntil <= now)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.OnlineUntil, (DateTimeOffset?)null), ct) > 0)
                await live.Publish(id, "ParticipantDisconnected");
        }
        var grants = await db.Reveals.Where(x => !x.ExpirationPublished && x.RevokedAt == null && x.ExpiresAt <= now)
            .Select(x => new { x.Id, x.ChallengeId }).Take(30).ToListAsync(ct);
        foreach (var grant in grants)
        {
            if (await db.Reveals.Where(x => x.Id == grant.Id && !x.ExpirationPublished && x.RevokedAt == null)
                .ExecuteUpdateAsync(x => x.SetProperty(r => r.ExpirationPublished, true), ct) > 0)
                await live.Publish(grant.ChallengeId, "ResultAccessExpired");
        }
    }

    private async Task TryLiveAssistance(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Store>();
        var now = clock.GetUtcNow();
        var id = await db.Challenges.Where(c => c.LiveAiDueAt <= now).OrderBy(c => c.LiveAiDueAt)
            .Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
        if (id is null) return;
        ReportContent content;
        async Task<bool> Permitted(CancellationToken token) =>
            await db.Challenges.AsNoTracking().AnyAsync(c => c.Id == id && c.Status == Stage.InProgress, token) &&
            await db.CurrentConsent(id.Value, token) is { Ai: true, Live: true } &&
            !await db.Deletions.AnyAsync(x => x.ChallengeId == id, token);
        await using (var claim = await db.Database.BeginTransactionAsync(ct))
        {
            var challenge = await db.LockChallenge(id.Value, ct);
            if (challenge?.LiveAiDueAt is not { } due || due > now) return;
            challenge.LiveAiDueAt = null;
            if (challenge.LiveAiClaimedAt is not null || !await Permitted(ct))
            {
                await db.SaveChangesAsync(ct);
                await claim.CommitAsync(ct);
                return;
            }
            challenge.LiveAiClaimedAt = now;
            var history = await db.QuestionsFor(id.Value, ct);
            content = scope.ServiceProvider.GetRequiredService<IAssessmentAnalysisService>().Analyse(history, 3);
            await db.SaveChangesAsync(ct);
            await claim.CommitAsync(ct);
        }
        var answer = await scope.ServiceProvider.GetRequiredService<IAiAnalysisService>().EnhanceAsync(content, Permitted, ct);
        if (answer.Content is null) return;
        db.ChangeTracker.Clear();
        await using var finish = await db.Database.BeginTransactionAsync(ct);
        var target = await db.LockChallenge(id.Value, ct);
        if (target is null || !await Permitted(ct)) return;
        target.PreliminaryAi = answer.Content;
        ParticipantFlow.Touch(target, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        await finish.CommitAsync(ct);
        await scope.ServiceProvider.GetRequiredService<LiveEvents>().Publish(id.Value, "SessionStateChanged");
    }

    private async Task TryAnalyse(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Store>();
        var live = scope.ServiceProvider.GetRequiredService<LiveEvents>();
        var now = clock.GetUtcNow();
        var id = await db.Jobs.Where(x => x.Status != JobStatus.Completed && x.AvailableAt <= now).OrderBy(x => x.AvailableAt)
            .Select(x => (Guid?)x.ChallengeId).FirstOrDefaultAsync(ct);
        if (id is null) return;
        Guid lease;
        ReportContent content;
        await using (var claim = await db.Database.BeginTransactionAsync(ct))
        {
            var challenge = await db.LockChallenge(id.Value, ct);
            var job = await db.Jobs.FindAsync([id.Value], ct);
            if (challenge is null || job is null || job.Status == JobStatus.Completed || job.AvailableAt > now) return;
            job.Status = JobStatus.Running;
            job.AvailableAt = now.AddMinutes(3);
            job.Attempts++;
            lease = job.Lease = Guid.NewGuid();
            var existing = await db.Reports.FindAsync([id.Value], ct);
            if (existing is null)
            {
                var history = await db.QuestionsFor(id.Value, ct);
                var threshold = await db.Settings.Select(x => x.MinimumIndexResponses).SingleAsync(ct);
                content = scope.ServiceProvider.GetRequiredService<IAssessmentAnalysisService>().Analyse(history, threshold);
                var created = new AnalysisReport { ChallengeId = id.Value, Content = content, GeneratedAt = now, Status = ReportStatus.AwaitingReview };
                if (challenge.BankVersion == BankVersions.V3)
                {
                    var draft = new ReportRevision { ChallengeId = id.Value, At = now, Status = ReportStatus.AwaitingReview };
                    db.ReportRevisions.Add(draft);
                    created.DraftRevisionId = draft.Id;
                    challenge.PreliminarySummary = null;
                }
                db.Reports.Add(created);
                challenge.Status = Stage.AnalysisCompleted;
                ParticipantFlow.Touch(challenge, now);
                db.Log(now, "AnalysisCompleted", challenge.Id);
            }
            else content = existing.Content;
            await db.SaveChangesAsync(ct);
            await claim.CommitAsync(ct);
        }
        await live.Publish(id.Value, "AnalysisStarted");
        await live.Publish(id.Value, "AnalysisCompleted");
        var ai = scope.ServiceProvider.GetRequiredService<IAiAnalysisService>();
        var suggested = await ai.EnhanceAsync(content, async token =>
            (await db.CurrentConsent(id.Value, token))?.Ai == true &&
            !await db.Deletions.AnyAsync(x => x.ChallengeId == id.Value, token), ct);
        db.ChangeTracker.Clear();
        await using (var finish = await db.Database.BeginTransactionAsync(ct))
        {
            var challenge = await db.LockChallenge(id.Value, ct);
            var job = await db.Jobs.FindAsync([id.Value], ct);
            if (challenge is null || job is null || job.Lease != lease || job.Status == JobStatus.Completed) return;
            var consent = await db.CurrentConsent(id.Value, ct);
            if (consent?.ShareSubmitted != true) return;
            var permitted = consent.Ai && !await db.Deletions.AnyAsync(x => x.ChallengeId == id.Value, ct);
            now = clock.GetUtcNow();
            var report = await db.Reports.FindAsync([id.Value], ct);
            if (report is not null && permitted && suggested.Content is not null)
            {
                report.Ai = suggested.Content;
                report.AiModel = suggested.Model;
                ParticipantFlow.Touch(challenge, now);
            }
            job.Status = JobStatus.Completed;
            await db.SaveChangesAsync(ct);
            await finish.CommitAsync(ct);
        }
        if (suggested.Content is not null) await live.Publish(id.Value, "SessionStateChanged");
    }
}
