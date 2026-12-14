using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using SoulChallenge.API;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.IntegrationTests;

public sealed class V2MigrationTests
{
    [Fact]
    public async Task AdditiveUpgradeKeepsLegacyAnswersAndReportsAndImportsV2Idempotently()
    {
        var raw = Environment.GetEnvironmentVariable("SOUL_TEST_CONNECTION") ??
            throw new InvalidOperationException("Set SOUL_TEST_CONNECTION for the migration test.");
        var connection = new NpgsqlConnectionStringBuilder(raw);
        if (connection.Database?.Contains("test", StringComparison.OrdinalIgnoreCase) != true)
            throw new InvalidOperationException("Run migrations against an isolated test database.");
        var schema = "migration_test_" + Guid.NewGuid().ToString("N");
        await using var control = new NpgsqlConnection(raw);
        await control.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE SCHEMA {schema}", control);
        await create.ExecuteNonQueryAsync();
        connection.SearchPath = schema;
        connection.Pooling = false;
        try
        {
            await using var db = new Store(new DbContextOptionsBuilder<Store>().UseNpgsql(connection.ConnectionString).Options);
            await db.GetService<IMigrator>().MigrateAsync("20261213062957_InitialSchema");
            var bank = await ReadLegacySeed();
            var source = bank[0];
            var legacyDefinition = JsonSerializer.SerializeToNode(source.Definition, Store.Json)!.AsObject();
            legacyDefinition.Remove("themes");
            legacyDefinition.Remove("neutralContext");
            foreach (var option in legacyDefinition["options"]!.AsArray().Select(node => node!.AsObject()))
            {
                option.Remove("tag");
                option.Remove("exclusive");
            }
            var definition = legacyDefinition.ToJsonString();
            var snapshot = new JsonObject { ["code"] = source.Code, ["version"] = 1, ["definition"] = legacyDefinition }.ToJsonString();
            var answer = source.Definition.Options[0].Id;
            var content = JsonSerializer.Serialize(new
            {
                answered = 1, skipped = 0, timedOut = 0,
                dimensions = new[] { new Dimension(source.Definition.Category, 1, 1, 42) },
                observations = Array.Empty<Observation>(), comparisons = Array.Empty<Observation>(),
                limitation = "Synthetic V1 report", version = "1.0.0"
            }, Store.Json);
            var template = Guid.NewGuid();
            var challengeId = Guid.NewGuid();
            var questionId = Guid.NewGuid();
            var reportId = Guid.NewGuid();
            var now = DateTimeOffset.FromUnixTimeSeconds(1_780_000_000);
            var deadline = now.AddSeconds(30);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "Templates" ("Id", "Name", "Description", "Active", "Focus")
                  VALUES ({template}, 'Migration fixture', '', TRUE, ARRAY[]::integer[]);
                INSERT INTO "Questions" ("Code", "Active", "CurrentVersion") VALUES ({source.Code}, TRUE, 1);
                INSERT INTO "Versions" ("QuestionCode", "Version", "Definition") VALUES ({source.Code}, 1, CAST({definition} AS jsonb));
                INSERT INTO "Challenges" ("Id", "ParticipantName", "Status", "CreatedAt", "LastActivity", "InvitationExpiresAt",
                    "StartedAt", "SubmittedAt", "QuestionCount", "QuestionSeconds", "RevealSeconds", "Adaptive", "TemplateId", "Revision")
                  VALUES ({challengeId}, 'Synthetic V1', {(int)Stage.Completed}, {now}, {deadline}, {deadline},
                    {now}, {deadline}, 15, 30, 60, TRUE, {template}, 5);
                INSERT INTO "Presented" ("Id", "ChallengeId", "Position", "Snapshot", "PresentedAt", "Deadline", "AnsweredAt", "Status", "Selected")
                  VALUES ({questionId}, {challengeId}, 1, CAST({snapshot} AS jsonb), {now}, {deadline}, {now}, {(int)ResponseStatus.Answered}, ARRAY[{answer}]);
                INSERT INTO "Reports" ("ChallengeId", "Id", "GeneratedAt", "Status", "Content")
                  VALUES ({challengeId}, {reportId}, {deadline}, {(int)ReportStatus.ApprovedForReveal}, CAST({content} AS jsonb));
                """);

            await db.Database.MigrateAsync();
            await QuestionBankService.SeedV2(db, CancellationToken.None);
            await QuestionBankService.SeedV2(db, CancellationToken.None);
            await QuestionBankService.SeedV3(db, CancellationToken.None);
            await QuestionBankService.SeedV3(db, CancellationToken.None);
            var challenge = await db.Challenges.SingleAsync();
            var stored = await db.Presented.SingleAsync();
            var report = await db.Reports.SingleAsync();
            Assert.Equal(Stage.Completed, challenge.Status);
            Assert.Equal(BankVersions.V1, challenge.BankVersion);
            Assert.Null(challenge.SelectionPool);
            Assert.Equal(BankVersions.V1, stored.Snapshot.BankVersion);
            Assert.Equal(deadline, stored.Deadline);
            Assert.Equal(ResponseStatus.Answered, stored.Status);
            Assert.Equal(new[] { answer }, stored.Selected);
            Assert.Equal(source.Definition.Text, stored.Snapshot.Definition.Text);
            Assert.Equal(42, report.Content.Dimensions.Single().Index);
            Assert.Null(AssessmentAnalysisService.ForDisplay(report.Content, [stored]).Dimensions.Single().Index);
            Assert.Equal(ReportStatus.ApprovedForReveal, report.Status);
            Assert.Equal(BankVersions.V1, (await db.Questions.FindAsync(source.Code))!.BankVersion);
            Assert.Equal(150, await db.Questions.CountAsync(x => x.BankVersion == BankVersions.V2));
            Assert.Equal(300, await db.Questions.CountAsync(x => x.BankVersion == BankVersions.V3));
            Assert.Equal(451, await db.Versions.CountAsync());
        }
        finally
        {
            await using var cleanup = new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", control);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    private static async Task<SeedItem[]> ReadLegacySeed()
    {
        await using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Seed", "questions.json"));
        return (await JsonSerializer.DeserializeAsync<SeedItem[]>(stream, Store.Json))!;
    }
}
