using System.Security.Cryptography;
using System.Text.Json;
using SoulChallenge.API;
using SoulChallenge.Application;
using SoulChallenge.Domain;
using SoulChallenge.Infrastructure;
using Xunit.Abstractions;

namespace SoulChallenge.UnitTests;

public sealed class V3AssessmentTests(ITestOutputHelper output)
{
    private static readonly BankSeed Seed = JsonSerializer.Deserialize<BankSeed>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Seed", "questions.v3.json")), Store.Json)!;
    private static readonly QuestionSnapshot[] Bank = Seed.Questions.Select(x => new QuestionSnapshot(x.Code, x.Version, x.Definition, Seed.BankVersion)).ToArray();
    private static readonly AdaptiveAssessmentEngine Engine = new();

    [Fact]
    public void BilingualBankHasValidImmutableContent()
    {
        QuestionBankService.ValidateV3Seed(Seed);
        Assert.Equal(300, Seed.Questions.Length);
        Assert.Equal(8, Bank.Select(q => q.Definition.V3!.Primary).Distinct().Count());
        Assert.Equal(300, Bank.Select(q => q.Definition.V3!.Malayalam).Distinct().Count());
        foreach (var q in Bank)
        {
            Assert.NotEmpty(q.Definition.RelatedIds!);
            Assert.Equal(QuestionTimingService.StandardSeconds(q.Definition.Difficulty), q.Definition.V3!.DefaultTimeSeconds);
            Assert.All(q.Definition.Options, o => Assert.True(QuestionRules.HasMalayalam(o.Malayalam, 360)));
        }
    }

    [Fact]
    public void OneThousandAdaptivePathsMeetBlueprintAndVary()
    {
        var sequences = new HashSet<string>();
        var sets = new HashSet<string>();
        var previous = new Queue<QuestionSnapshot[]>();
        var recent = new Dictionary<string, int>(StringComparer.Ordinal);
        var overlap = 0;
        var fallback = 0;
        for (var index = 0; index < 1000; index++)
        {
            var seed = SHA256.HashData(BitConverter.GetBytes(index));
            var history = new List<ChallengeQuestion>();
            var response = (index % 5) switch { 0 => ResponseStatus.Skipped, 1 => ResponseStatus.TimedOut, _ => ResponseStatus.Answered };
            for (var position = 1; position <= 30; position++)
            {
                var next = Engine.Select(seed, true, [], Bank, history, recent);
                if (position == 30)
                {
                    var rejected = new HashSet<string>();
                    while (sets.Contains(QuestionSelectionHistoryService.Fingerprint(history.Select(x => x.Snapshot.Code).Append(next.Code), false)))
                    {
                        rejected.Add(next.Code);
                        try { next = Engine.Select(seed, true, [], Bank, history, recent, rejected); }
                        catch (QuestionConfigurationException) { fallback++; break; }
                    }
                }
                var ids = response == ResponseStatus.Answered ? Choices(next, index + position) : [];
                history.Add(new() { Position = position, Snapshot = next, Status = response, Selected = ids });
            }
            var chosen = history.Select(x => x.Snapshot).ToArray();
            var codes = chosen.Select(x => x.Code).ToHashSet();
            Assert.Equal(30, codes.Count);
            Assert.Equal(8, chosen.Take(16).GroupBy(q => q.Definition.V3!.Primary).Count());
            Assert.All(chosen.Take(16).GroupBy(q => q.Definition.V3!.Primary), g => Assert.Equal(2, g.Count()));
            Assert.All(chosen.Take(16), q => Assert.Equal(QuestionPhase.Core, q.Definition.V3!.Phase));
            Assert.All(chosen.Skip(16).Take(5), q => Assert.Equal(QuestionPhase.Adaptive, q.Definition.V3!.Phase));
            Assert.Equal(6, chosen.Skip(21).Take(6).Select(q => q.Definition.V3!.Principle).Distinct().Count());
            Assert.All(chosen.Skip(21).Take(6), q => Assert.Equal(QuestionPhase.Comparison, q.Definition.V3!.Phase));
            Assert.All(chosen.Skip(27).Take(2), q => Assert.Equal(QuestionPhase.Clarification, q.Definition.V3!.Phase));
            Assert.Equal(QuestionType.Reflection, chosen[^1].Definition.Type);
            Assert.Equal([12, 7, 4, 4, 2, 1], new[] { QuestionType.SituationalJudgement, QuestionType.SingleChoice,
                QuestionType.MultipleSelection, QuestionType.YesNo, QuestionType.PriorityRanking, QuestionType.Reflection }
                .Select(t => chosen.Count(q => q.Definition.Type == t)).ToArray());
            Assert.Throws<QuestionConfigurationException>(() => Engine.Select(seed, true, [], Bank, history));
            sequences.Add(QuestionSelectionHistoryService.Fingerprint(chosen.Select(q => q.Code), true));
            sets.Add(QuestionSelectionHistoryService.Fingerprint(codes, false));
            overlap = Math.Max(overlap, previous.Select(q => q.Count(x => codes.Contains(x.Code))).DefaultIfEmpty().Max());
            previous.Enqueue(chosen);
            foreach (var code in codes) recent[code] = recent.GetValueOrDefault(code) + 1;
            if (previous.Count > 100)
                foreach (var q in previous.Dequeue()) recent[q.Code]--;
        }
        output.WriteLine($"1,000 V3 simulated paths; distinct sets {sets.Count}; distinct sequences {sequences.Count}; max recent overlap {overlap}/30; final-set fallbacks {fallback}.");
        Assert.Equal(1000, sets.Count);
        Assert.Equal(1000, sequences.Count);
        Assert.Equal(0, fallback);
    }

    [Fact]
    public void ConfirmedChoicesCanChangeAdaptiveSelectionAndBilingualConclusions()
    {
        bool changed = false;
        for (var index = 0; index < 35 && !changed; index++)
        {
            var seed = SHA256.HashData(BitConverter.GetBytes(index));
            var history = Enumerable.Range(1, 16).Aggregate(new List<ChallengeQuestion>(), (list, pos) =>
            {
                var next = Engine.Select(seed, true, [], Bank, list);
                list.Add(new() { Position = pos, Snapshot = next, Status = ResponseStatus.Answered, Selected = Choices(next, 0) });
                return list;
            });
            var initial = Engine.Select(seed, true, [], Bank, history);
            foreach (var choice in history.TakeLast(5)) choice.Selected = Choices(choice.Snapshot, 2);
            changed = Engine.Select(seed, true, [], Bank, history).Code != initial.Code;
        }
        Assert.True(changed);

        ChallengeQuestion[] Series(string tag) => Bank
            .Where(q => q.Definition.Type == QuestionType.SituationalJudgement && q.Definition.Options.Any(o => o.Tag == tag))
            .DistinctBy(q => q.Definition.V3!.Context).Take(6)
            .Select((q, i) => new ChallengeQuestion { Position = i + 1, Snapshot = q, Status = ResponseStatus.Answered,
                Selected = [q.Definition.Options.First(o => o.Tag == tag).Id] }).ToArray();
        var analyzer = new AssessmentAnalysisService();
        var open = analyzer.Analyse(Series("OPEN"), 2);
        var care = analyzer.Analyse(Series("CARE"), 2);
        Assert.NotEqual(open.SoulSummary!.Conclusion.En, care.SoulSummary!.Conclusion.En);
        Assert.NotEqual(open.SoulSummary.Conclusion.Ml, care.SoulSummary.Conclusion.Ml);
        Assert.All(open.SoulSummary.Priorities.SelectMany(x => x.References), reference =>
            Assert.Contains(open.Evidence!, item => item.Reference == reference));
        Assert.All(open.Dimensions, x => Assert.Null(x.Index));
        var skipped = Series("CARE");
        foreach (var item in skipped) { item.Status = ResponseStatus.Skipped; item.Selected = []; }
        var limited = analyzer.Analyse(skipped, 2);
        Assert.Empty(limited.SoulSummary!.Priorities);
        Assert.Equal(8, limited.SoulSummary.Clarifications.Length);
    }

    [Fact]
    public void TimedWindowsAndLanguageAllowanceAreBounded()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_789_000_000);
        var challenge = new Challenge { BankVersion = BankVersions.V3 };
        foreach (var (difficulty, seconds) in new[] { (Difficulty.Introductory, 30), (Difficulty.Intermediate, 45), (Difficulty.Complex, 60) })
        {
            challenge.TimingMode = TimingMode.Standard;
            var definition = Bank.First(x => x.Definition.Difficulty == difficulty).Definition;
            var question = new ChallengeQuestion { Snapshot = new("QA", 1, definition, BankVersions.V3), PresentedAt = now,
                Deadline = QuestionTimingService.Deadline(challenge, definition, now) };
            Assert.Equal(now.AddSeconds(seconds), question.Deadline);
            QuestionTimingService.AccommodateLanguage(challenge, question, question.Id, now.AddSeconds(1));
            QuestionTimingService.AccommodateLanguage(challenge, question, question.Id, now.AddSeconds(2));
            Assert.Equal(now.AddSeconds(seconds + 10), question.Deadline);
            challenge.TimingMode = TimingMode.Extended;
            Assert.Equal(now.AddSeconds(seconds * 2), QuestionTimingService.Deadline(challenge, definition, now));
            challenge.TimingMode = TimingMode.Untimed;
            Assert.Equal(DateTimeOffset.MaxValue, QuestionTimingService.Deadline(challenge, definition, now));
        }
    }

    [Fact]
    public void MalayalamPdfContainsShapedEmbeddedFont()
    {
        var history = Bank.Take(25).Select((q, i) => new ChallengeQuestion { Position = i + 1, Snapshot = q,
            Status = ResponseStatus.Answered, Selected = Choices(q, i) }).ToArray();
        var report = new AnalysisReport { Content = new AssessmentAnalysisService().Analyse(history, 2), GeneratedAt = DateTimeOffset.UtcNow,
            Status = ReportStatus.AwaitingReview };
        var bytes = new ReportGenerationService().Pdf(new() { ParticipantName = "Synthetic V3 PDF" }, report, history, [], "ml");
        var raw = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.StartsWith("%PDF", raw);
        Assert.Contains("NotoSansMalayalam", raw);
        Assert.Contains("/FontFile", raw);
        if (Environment.GetEnvironmentVariable("SOUL_TEST_MALAYALAM_PDF") is { Length: > 0 } path)
            File.WriteAllBytes(path, bytes);
    }

    private static string[] Choices(QuestionSnapshot snapshot, int index)
    {
        var q = snapshot.Definition;
        var ids = q.Options.Where(o => !o.Exclusive).Select(o => o.Id).ToArray();
        if (q.Type == QuestionType.PriorityRanking)
            return ids.Skip(index % ids.Length).Concat(ids.Take(index % ids.Length)).ToArray();
        return [ids[index % ids.Length]];
    }
}
