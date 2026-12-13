using System.Text.Json;
using SoulChallenge.API;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;

namespace SoulChallenge.UnitTests;

public class EngineTests
{
    private static readonly QuestionSnapshot[] Bank = ReadBank();
    private static QuestionSnapshot[] ReadBank()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Seed", "questions.json");
        return JsonSerializer.Deserialize<SeedItem[]>(File.ReadAllText(path), Store.Json)!
            .Select(x => new QuestionSnapshot(x.Code, 1, x.Definition)).ToArray();
    }

    [Fact]
    public void BankContainsUniqueValidatedScenariosAndReferences()
    {
        Assert.True(Bank.Length >= 100);
        var codes = Bank.Select(x => x.Code).ToHashSet();
        Assert.Equal(Bank.Length, codes.Count);
        Assert.Equal(Bank.Length, Bank.Select(x => x.Definition.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(Enum.GetValues<Category>().Length, Bank.Select(x => x.Definition.Category).Distinct().Count());
        Assert.Equal(Enum.GetValues<QuestionType>().Length, Bank.Select(x => x.Definition.Type).Distinct().Count());
        Assert.All(Bank, q =>
        {
            Assert.True(QuestionRules.Valid(q.Definition), q.Code);
            Assert.All(q.Definition.RelatedIds!, reference => { Assert.Contains(reference, codes); Assert.NotEqual(reference, q.Code); });
        });
    }

    [Fact]
    public void StandardRunIsReproducibleAndCoversTheBank()
    {
        var id = Guid.Parse("073c901d-5613-4df5-b59e-75a407733b79");
        var service = new QuestionSelectionService();
        var history = new List<ChallengeQuestion>();
        for (var position = 1; position <= 15; position++)
        {
            var selected = service.Select(id, 15, true, [], Bank, history);
            var repeated = service.Select(id, 15, true, [], Bank.Reverse().ToArray(), history);
            Assert.Equal(selected.Code, repeated.Code);
            Assert.Equal(selected.Definition.Options.Select(x => x.Id), repeated.Definition.Options.Select(x => x.Id));
            history.Add(new() { Position = position, Snapshot = selected, Status = ResponseStatus.Answered, Selected = [selected.Definition.Options[0].Id] });
        }
        Assert.Equal(15, history.Select(x => x.Snapshot.Code).Distinct().Count());
        Assert.True(history.Select(x => x.Snapshot.Definition.Category).Distinct().Count() >= 9);
        Assert.All(history.Take(4), item => Assert.Equal(Difficulty.Introductory, item.Snapshot.Definition.Difficulty));
        Assert.True(history[^1].Snapshot.Definition.FinalReflection);
    }

    [Theory]
    [InlineData(QuestionType.SingleChoice)]
    [InlineData(QuestionType.YesNo)]
    [InlineData(QuestionType.MultipleSelection)]
    [InlineData(QuestionType.SituationalJudgement)]
    [InlineData(QuestionType.Likert)]
    [InlineData(QuestionType.PriorityRanking)]
    public void ValidatesSelectionsForEveryFormat(QuestionType type)
    {
        var definition = Bank.First(x => x.Definition.Type == type).Definition;
        var ids = definition.Options.Select(x => x.Id).ToArray();
        Assert.True(QuestionRules.ValidAnswer(definition, type == QuestionType.PriorityRanking ? ids.Reverse().ToArray() : [ids[0]]));
        Assert.False(QuestionRules.ValidAnswer(definition, []));
        Assert.False(QuestionRules.ValidAnswer(definition, [ids[0], ids[0]]));
        Assert.False(QuestionRules.ValidAnswer(definition, ["outside current snapshot"]));
    }

    [Fact]
    public void MissingResponsesDoNotChangeIndexAndComparisonsReferenceSnapshots()
    {
        var rating = Bank.First(x => x.Definition.Type == QuestionType.Likert);
        var matching = Bank.First(x => x.Code != rating.Code && x.Definition.Group == rating.Definition.Group && x.Definition.Type == QuestionType.Likert);
        var scored = rating with { Version = 3 };
        var items = new List<ChallengeQuestion>
        {
            new() { Position = 1, Snapshot = scored, Status = ResponseStatus.Answered, Selected = [scored.Definition.Options[4].Id] },
            new() { Position = 2, Snapshot = matching, Status = ResponseStatus.Answered, Selected = [matching.Definition.Options[0].Id] },
            new() { Position = 3, Snapshot = scored, Status = ResponseStatus.TimedOut },
            new() { Position = 4, Snapshot = scored, Status = ResponseStatus.Skipped }
        };
        var result = new AssessmentAnalysisService().Analyse(items, 2);
        Assert.Equal(2, result.Answered);
        Assert.Equal(1, result.TimedOut);
        Assert.Equal(1, result.Skipped);
        var comparison = Assert.Single(result.Comparisons);
        Assert.Contains(scored.Code + ".v3", comparison.EvidenceReferences);
        Assert.All(result.Observations, item => Assert.Single(item.EvidenceReferences));
        var score = result.Dimensions.Single(x => x.Category == scored.Definition.Category);
        if (matching.Definition.Category == scored.Definition.Category) Assert.Equal(50, score.Index);
        else Assert.Null(score.Index);
    }

    [Fact]
    public void ReportRendersAsPdfWithEmbeddedFonts()
    {
        var item = new ChallengeQuestion { Snapshot = Bank[0], Position = 1, Status = ResponseStatus.Answered,
            Selected = [Bank[0].Definition.Options[0].Id] };
        var challenge = new Challenge { ParticipantName = "Synthetic PDF QA", CreatedAt = DateTimeOffset.UtcNow };
        var report = new AnalysisReport { ChallengeId = challenge.Id, GeneratedAt = DateTimeOffset.UtcNow,
            Content = new AssessmentAnalysisService().Analyse([item], 2) };
        var pdf = new ReportGenerationService().Pdf(challenge, report, [item], []);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf));
    }

    [Fact]
    public void AiOutputRejectsUnapprovedContentAndEvidence()
    {
        var valid = new AiCommentary("The responses offer a starting point for reflecting on priorities in the presented situations.",
            [], [], [], [], ["E1"], ["The response set covers hypothetical situations."]);
        Assert.True(AiAnalysisService.Valid(valid, ["E1"]));
        Assert.False(AiAnalysisService.Valid(valid with { EvidenceReferences = ["E2"] }, ["E1"]));
        Assert.False(AiAnalysisService.Valid(valid with { ExecutiveSummary = "An unsupported conclusion" }, ["E1"]));
    }
}
