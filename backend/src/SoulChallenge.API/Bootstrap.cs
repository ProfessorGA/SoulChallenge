using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.API;

public sealed record SeedItem(string Code, QuestionDefinition Definition);

public static class Bootstrap
{
    public static readonly Guid DefaultTemplate = Guid.Parse("837a0824-a952-43d8-916b-10ee36837186");

    public static async Task Initialize(IServiceProvider services, IConfiguration config, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Store>();
        await db.Database.MigrateAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(716291004)", ct);
        await using var seed = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Seed", "questions.json"));
        var items = await JsonSerializer.DeserializeAsync<SeedItem[]>(seed, Store.Json, ct) ?? [];
        if (items.Length < 100 || items.Any(x => !QuestionRules.Valid(x.Definition)))
            throw new InvalidOperationException("The built-in question bank failed validation.");
        var existing = (await db.Questions.Select(x => x.Code).ToListAsync(ct)).ToHashSet();
        foreach (var item in items.Where(x => !existing.Contains(x.Code)))
            db.Questions.Add(new() { Code = item.Code, Versions = [new() { QuestionCode = item.Code, Version = 1, Definition = item.Definition }] });
        if (!await db.Templates.AnyAsync(x => x.Id == DefaultTemplate, ct))
            db.Templates.Add(new() { Id = DefaultTemplate, Name = "Core reflection", Description = "A balanced tour of character and relationship values." });
        if (!await db.Settings.AnyAsync(ct))
            db.Settings.Add(new()
            {
                DefaultQuestionCount = Math.Clamp(config.GetValue("Application:DefaultQuestionCount", 15), 5, 25),
                DefaultQuestionSeconds = Math.Clamp(config.GetValue("Application:DefaultQuestionTimeSeconds", 30), 30, 180),
                DefaultRevealDurationSeconds = Math.Clamp(config.GetValue("Application:DefaultRevealDurationSeconds", 60), 15, 600)
            });
        await db.SaveChangesAsync(ct);
        await QuestionBankService.SeedV2(db, ct);
        await QuestionBankService.SeedV3(db, ct);
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (!await roles.RoleExistsAsync(Secrets.Admin))
            Require(await roles.CreateAsync(new(Secrets.Admin)));
        var username = config["ADMIN_INITIAL_USERNAME"] ?? "Alens227";
        var user = await users.FindByNameAsync(username);
        if (user is null && config["ADMIN_INITIAL_PASSWORD"] is { Length: > 0 } password)
        {
            user = new() { UserName = username, LockoutEnabled = true };
            Require(await users.CreateAsync(user, password));
            Require(await users.AddToRoleAsync(user, Secrets.Admin));
        }
        else if (user is null && (await users.GetUsersInRoleAsync(Secrets.Admin)).Count == 0)
            throw new InvalidOperationException("Set ADMIN_INITIAL_PASSWORD for the first administrator bootstrap.");
        await tx.CommitAsync(ct);
    }

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException("Administrator bootstrap validation failed: " + string.Join(", ", result.Errors.Select(x => x.Code)));
    }
}
