using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed class LiveEvents(IHubContext<ChallengeHub> hub, TimeProvider clock, ILogger<LiveEvents> logger)
{
    public static string Group(Guid id, string role) => $"challenge:{id}:{role}";
    public const string Dashboard = "administrator:dashboard";

    public async Task Publish(Guid id, string name)
    {
        try
        {
            var notice = new { eventId = Guid.NewGuid(), challengeId = id, at = clock.GetUtcNow() };
            await hub.Clients.Groups(Group(id, "admin"), Group(id, "participant"), Dashboard).SendAsync(name, notice);
        }
        catch (Exception error) { logger.LogWarning("Realtime notification failed with {ErrorType}.", error.GetType().Name); }
    }
}

[Authorize(Policy = "Live")]
public sealed class ChallengeHub(Store db, TimeProvider clock, LiveEvents live) : Hub
{
    public override async Task OnConnectedAsync()
    {
        if (Context.User!.IsInRole(Secrets.Participant))
        {
            var id = ParticipantFlow.Id(Context.User);
            await Groups.AddToGroupAsync(Context.ConnectionId, LiveEvents.Group(id, "participant"));
            await Presence(id, true);
        }
        await base.OnConnectedAsync();
    }

    public async Task Watch(Guid id)
    {
        if (!Context.User!.IsInRole(Secrets.Admin)) throw new HubException("Access denied.");
        if (!await db.Challenges.AnyAsync(x => x.Id == id, Context.ConnectionAborted)) throw new HubException("Challenge unavailable.");
        if (Context.Items.TryGetValue("active", out var previous) && previous is Guid old)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, LiveEvents.Group(old, "admin"));
        await Groups.AddToGroupAsync(Context.ConnectionId, LiveEvents.Group(id, "admin"));
        Context.Items["active"] = id;
    }

    public Task WatchDashboard() => Context.User!.IsInRole(Secrets.Admin)
        ? Groups.AddToGroupAsync(Context.ConnectionId, LiveEvents.Dashboard) : throw new HubException("Access denied.");

    public async Task Heartbeat()
    {
        if (Context.User!.IsInRole(Secrets.Participant)) await Presence(ParticipantFlow.Id(Context.User), true);
    }

    private async Task Presence(Guid id, bool active)
    {
        var ct = Context.ConnectionAborted;
        var now = clock.GetUtcNow();
        var row = await db.Sessions.Where(x => x.ChallengeId == id && x.ExpiresAt > now)
            .Select(x => new { x.OnlineUntil, x.LastSeen }).SingleOrDefaultAsync(ct);
        if (row is null) { Context.Abort(); return; }
        if (active && row.LastSeen > now.AddSeconds(-5) && row.OnlineUntil > now) return;
        await db.Sessions.Where(x => x.ChallengeId == id).ExecuteUpdateAsync(x => x
            .SetProperty(s => s.LastSeen, now).SetProperty(s => s.OnlineUntil, now.AddSeconds(40)), ct);
        if (row.OnlineUntil <= now || row.OnlineUntil is null) await live.Publish(id, "ParticipantReconnected");
    }
}
