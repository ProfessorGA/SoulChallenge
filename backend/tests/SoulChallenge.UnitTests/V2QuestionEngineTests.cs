using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using SoulChallenge.API;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;
using Xunit.Abstractions;

namespace SoulChallenge.UnitTests;

public sealed class V2QuestionEngineTests(ITestOutputHelper output)
{
    private static readonly BankSeed Seed = JsonSerializer.Deserialize<BankSeed>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Seed", "questions.v2.json")), Store.Json)!;
    private static readonly QuestionSnapshot[] Bank = Seed.Questions.Select(q => new QuestionSnapshot(q.Code, q.Version, q.Definition, Seed.BankVersion)).ToArray();

    [Fact]
    public void SuppliedBankIsCompleteAndDescriptive()
    {
        QuestionBankService.ValidateSeed(Seed);
        Assert.Equal(15, Bank.Select(q => q.Definition.Category).Distinct().Count());
        Assert.All(Bank.GroupBy(q => q.Definition.Category), category => Assert.Equal(10, category.Count()));
        Assert.Equal(623, Bank.Sum(q => q.Definition.Options.Length));
        Assert.All(Bank.SelectMany(q => q.Definition.Options), option => Assert.Null(option.Index));
        foreach (var q in Bank.Where(q => q.Definition.Type == QuestionType.MultipleSelection))
        {
            var none = Assert.Single(q.Definition.Options, o => o.Exclusive);
            Assert.Equal("None of these", none.Text);
            Assert.True(QuestionRules.ValidAnswer(q.Definition, [none.Id]));
            Assert.False(QuestionRules.ValidAnswer(q.Definition, [none.Id, q.Definition.Options[0].Id]));
            Assert.False(QuestionRules.ValidAnswer(q.Definition, q.Definition.Options.Take(4).Select(o => o.Id).ToArray()));
        }
    }

    [Fact]
    public void OneThousandPathsMeetTheStandardBlueprint()
    {
        var selector = new AdaptiveQuestionEngine();
        var sets = new HashSet<string>();
        var sequences = new HashSet<string>();
        var recorded = new List<ulong[]>();
        var formats = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var usage = new Dictionary<string, int>(StringComparer.Ordinal);
        var recent = new Queue<string[]>();
        var index = Bank.Select((q, i) => (q.Code, i)).ToDictionary(q => q.Code, q => q.i);
        var overlap = 0;
        var fallback = 0;
        var changed = false;
        for (var i = 0; i < 1000; i++)
        {
            var seed = SHA256.HashData(BitConverter.GetBytes(i));
            var history = new List<ChallengeQuestion>();
            for (var position = 1; position <= 15; position++)
            {
                var next = selector.Select(seed, 15, true, [], Bank, history, usage);
                if (position == 15)
                {
                    var excluded = new HashSet<string>();
                    while (sets.Contains(SetOf(history, next)) && excluded.Add(next.Code))
                    {
                        try { next = selector.Select(seed, 15, true, [], Bank, history, usage, excluded); }
                        catch (QuestionConfigurationException) { fallback++; break; }
                    }
                }
                if (position == 5 && i % 4 >= 2 && !changed)
                {
                    var last = history[^1];
                    var original = last.Selected;
                    var alternate = last.Snapshot.Definition.Options.FirstOrDefault(o => !o.Exclusive && !original.Contains(o.Id));
                    if (alternate is not null && last.Snapshot.Definition.Type != QuestionType.PriorityRanking)
                    {
                        last.Selected = [alternate.Id];
                        changed = selector.Select(seed, 15, true, [], Bank, history, usage).Code != next.Code;
                        last.Selected = original;
                    }
                }
                var q = next.Definition;
                if (!formats.TryGetValue(next.Code, out var orders)) formats[next.Code] = orders = [];
                orders.Add(string.Join("", q.Options.Select(x => x.Id)));
                var answer = q.Type == QuestionType.PriorityRanking ? q.Options.Select(x => x.Id).ToArray()
                    : new[] { q.Options[(i + position) % q.Options.Length].Id };
                var status = (i % 4) switch { 0 => ResponseStatus.Skipped, 1 => ResponseStatus.TimedOut, _ => ResponseStatus.Answered };
                history.Add(new() { Position = position, Snapshot = next, Status = status,
                    Selected = status == ResponseStatus.Answered ? answer : [] });
            }
            var items = history.Select(x => x.Snapshot).ToArray();
            var codes = items.Select(x => x.Code).ToArray();
            Assert.Equal(15, codes.Distinct().Count());
            Assert.Equal(QuestionType.Reflection, items[^1].Definition.Type);
            Assert.Single(items.Skip(12).Take(2), q => q.Definition.Category == Category.ContextAndConsistency);
            var themes = items.GroupBy(q => q.Definition.Category).ToArray();
            Assert.True(themes.Length >= 10);
            Assert.All(themes, group => Assert.InRange(group.Count(), 1, 2));
            Assert.True(themes.Count(group => AdaptiveQuestionEngine.General.Contains(group.Key)) >= 4);
            Assert.True(themes.Count(group => AdaptiveQuestionEngine.Relationship.Contains(group.Key)) >= 4);
            Assert.Equal(2, items.Take(4).Count(item => AdaptiveQuestionEngine.General.Contains(item.Definition.Category)));
            foreach (var (format, count) in AdaptiveQuestionEngine.StandardFormats)
                Assert.Equal(count, items.Count(q => q.Definition.Type == format));
            if (i % 4 < 2)
                Assert.True(items.Single(q => q.Definition.Category == Category.ContextAndConsistency).Definition.NeutralContext);
            sets.Add(QuestionSelectionHistoryService.Fingerprint(codes, false));
            sequences.Add(QuestionSelectionHistoryService.Fingerprint(codes, true));
            var bits = new ulong[3];
            foreach (var code in codes)
            {
                var bit = index[code];
                bits[bit / 64] |= 1UL << (bit % 64);
                usage[code] = usage.GetValueOrDefault(code) + 1;
            }
            foreach (var previous in recorded)
                overlap = Math.Max(overlap, BitOperations.PopCount(bits[0] & previous[0]) + BitOperations.PopCount(bits[1] & previous[1]) + BitOperations.PopCount(bits[2] & previous[2]));
            recorded.Add(bits);
            recent.Enqueue(codes);
            if (recent.Count > 100)
                foreach (var code in recent.Dequeue()) usage[code]--;
        }
        Assert.True(changed, "A different selected option must be able to change a later eligible selection.");
        Assert.True(sets.Count > 950);
        Assert.Equal(1000, sequences.Count);
        Assert.All(Bank.Where(q => q.Definition.Type == QuestionType.YesNo && formats.ContainsKey(q.Code)),
            q => Assert.Equal("ABC", Assert.Single(formats[q.Code])));
        Assert.Contains(Bank, q => q.Definition.Type == QuestionType.PriorityRanking && formats.GetValueOrDefault(q.Code)?.Count > 1);
        output.WriteLine($"1,000 paths; {sets.Count} distinct sets; {sequences.Count} distinct sequences; maximum overlap {overlap}/15; {fallback} final-set fallbacks.");
    }

    [Fact]
    public void EvidenceIsItemSpecificAndNeverUsesWeights()
    {
        var first = Bank.Single(x => x.Code == "SC2-P02");
        var second = Bank.Single(x => x.Code == "SC2-C01");
        var multi = Bank.Single(x => x.Code == "SC2-H10");
        var ranking = Bank.Single(x => x.Code == "SC2-G10");
        var items = new[]
        {
            new ChallengeQuestion { Snapshot = first, Status = ResponseStatus.Answered, Selected = ["A"] },
            new ChallengeQuestion { Snapshot = second, Status = ResponseStatus.Answered, Selected = ["B"] },
            new ChallengeQuestion { Snapshot = multi, Status = ResponseStatus.Answered, Selected = ["A", "D"] },
            new ChallengeQuestion { Snapshot = ranking, Status = ResponseStatus.Answered, Selected = ["D", "E", "B", "A", "C"] },
            new ChallengeQuestion { Snapshot = Bank[0], Status = ResponseStatus.TimedOut }
        };
        var report = new AssessmentAnalysisService().Analyse(items, 2);
        Assert.Equal("2.0.0", report.BankVersion);
        Assert.Equal(5, report.Positions);
        Assert.Equal(1, report.TimedOut);
        Assert.All(report.Dimensions, d => Assert.Null(d.Index));
        var scale = report.Observations[0];
        Assert.Contains("this statement", scale.Interpretation);
        Assert.Contains(report.Comparisons, x => x.EvidenceReferences.SequenceEqual(["SC2-P02.v1", "SC2-C01.v1"]));
        Assert.Single(report.Evidence![2].Priorities);
        Assert.Equal(new[] { "D", "E", "B", "A", "C" }, report.Evidence[3].OptionIds);
        Assert.Single(report.Evidence[3].Priorities);
        Assert.Empty(new ResponseConsistencyService().Compare(items.Take(1).ToArray()));
    }

    private static string SetOf(List<ChallengeQuestion> history, QuestionSnapshot next) =>
        QuestionSelectionHistoryService.Fingerprint(history.Select(x => x.Snapshot.Code).Append(next.Code), false);
}
