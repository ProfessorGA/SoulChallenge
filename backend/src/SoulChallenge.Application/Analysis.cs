using SoulChallenge.Domain;

namespace SoulChallenge.Application;

public interface IAssessmentScoringService
{
    Dimension[] Score(IReadOnlyList<ChallengeQuestion> items, int threshold);
}
public interface IResponseConsistencyService
{
    Observation[] Compare(IReadOnlyList<ChallengeQuestion> items);
}
public interface IAssessmentAnalysisService
{
    ReportContent Analyse(IReadOnlyList<ChallengeQuestion> items, int threshold);
}
public interface IAiAnalysisService
{
    Task<(AiCommentary? Content, string? Model)> EnhanceAsync(ReportContent report, Func<CancellationToken, Task<bool>> permitted, CancellationToken ct);
}
public interface IReportGenerationService
{
    byte[] Pdf(Challenge challenge, AnalysisReport report, IReadOnlyList<ChallengeQuestion> questions, IReadOnlyList<ReportRevision> revisions,
        string language = "en");
}

public sealed class AssessmentAnalysisService : IAssessmentScoringService, IResponseConsistencyService, IAssessmentAnalysisService
{
    private const string Limits = "Hypothetical choices describe expressed preferences in specific contexts. Context, question selection and missing responses limit interpretation.";
    private const string LegacyNote = "This assessment used the V1 bank. Interpret its historical observations as item-specific reflections.";
    private const string V2Note = "These original questions are unvalidated. Different question sets are not statistically equivalent. Coverage describes which items were presented and answered.";
    private readonly ResponseConsistencyService consistency = new();
    private readonly SoulSummaryGenerationService summaries = new();

    public Dimension[] Score(IReadOnlyList<ChallengeQuestion> items, int threshold) =>
        items.GroupBy(x => x.Snapshot.Definition.Category).Select(group =>
        {
            var answered = group.Where(x => x.Status == ResponseStatus.Answered).ToArray();
            if (group.First().Snapshot.BankVersion != BankVersions.V1) return new Dimension(group.Key, group.Count(), answered.Length, null);
            var values = answered.Select(x => Chosen(x).Where(o => o.Index.HasValue).Select(o => o.Index!.Value).ToArray())
                .Where(x => x.Length > 0).Select(x => x.Average()).ToArray();
            return new Dimension(group.Key, group.Count(), answered.Length,
                values.Length >= threshold ? (int)Math.Round(values.Average()) : null);
        }).ToArray();

    public Observation[] Compare(IReadOnlyList<ChallengeQuestion> items) => items.FirstOrDefault()?.Snapshot.BankVersion == BankVersions.V2
        ? consistency.Compare(items) : items.Where(x => x.Status == ResponseStatus.Answered && x.Snapshot.Definition.Group is not null)
            .GroupBy(x => x.Snapshot.Definition.Group)
            .SelectMany(group => group.Zip(group.Skip(1)))
            .Select(pair => (First: pair.First, Second: pair.Second, A: Chosen(pair.First).FirstOrDefault()?.Theme, B: Chosen(pair.Second).FirstOrDefault()?.Theme))
            .Where(x => x.A is not null && x.B is not null)
            .Select(x => new Observation(x.A == x.B ? $"Both scenarios included an emphasis on {x.A}." :
                $"One scenario emphasized {x.A}, while another emphasized {x.B}.",
                [Reference(x.First), Reference(x.Second)],
                "The scenarios differ and may invite different priorities.",
                "What details would change which priority you consider first?")).ToArray();

    public ReportContent Analyse(IReadOnlyList<ChallengeQuestion> items, int threshold)
    {
        var bank = items.FirstOrDefault()?.Snapshot.BankVersion ?? BankVersions.V1;
        var answered = items.Where(x => x.Status == ResponseStatus.Answered).ToArray();
        if (bank == BankVersions.V3)
        {
            var summary = summaries.Generate(items);
            return new(answered.Length, items.Count(x => x.Status == ResponseStatus.Skipped), items.Count(x => x.Status == ResponseStatus.TimedOut),
                Score(items, threshold), [], [], summary.Limitation.En, "3.0", bank, items.Count, Coverage(items),
                answered.Select(SoulSummaryGenerationService.Evidence).ToArray(), summary);
        }
        var evidence = bank == BankVersions.V2 ? answered.Select(ResponseInterpretationService.Evidence).ToArray() : null;
        var observations = evidence is not null ? evidence.Select(ResponseInterpretationService.Interpret).ToArray() :
            answered.Select(x => new Observation(
                $"In this scenario, the selected response emphasized {string.Join(", ", Chosen(x).Select(o => o.Theme).Distinct())}.",
                [Reference(x)], "This observation applies to the presented situation.",
                "Which fact in the scenario mattered most to your choice?")).ToArray();
        return new(answered.Length, items.Count(x => x.Status == ResponseStatus.Skipped), items.Count(x => x.Status == ResponseStatus.TimedOut),
            Score(items, threshold), observations, Compare(items), bank == BankVersions.V2 ? $"{Limits} {V2Note}" : Limits,
            bank == BankVersions.V2 ? "2.0" : "1.0", bank, items.Count, Coverage(items), evidence);
    }

    public static ReportContent ForDisplay(ReportContent content, IReadOnlyList<ChallengeQuestion>? history = null)
    {
        if (content.BankVersion != BankVersions.V1) return content;
        return content with
        {
            Positions = content.Positions > 0 ? content.Positions : content.Answered + content.Skipped + content.TimedOut,
            Formats = content.Formats ?? (history is null ? [] : Coverage(history)),
            Dimensions = content.Dimensions.Select(d => d with { Index = null }).ToArray(),
            Limitation = content.Limitation.Contains(LegacyNote, StringComparison.Ordinal) ? content.Limitation : $"{content.Limitation} {LegacyNote}"
        };
    }

    private static FormatCoverage[] Coverage(IReadOnlyList<ChallengeQuestion> items) => items.GroupBy(x => x.Snapshot.Definition.Type)
        .OrderBy(x => x.Key).Select(x => new FormatCoverage(x.Key, x.Count(), x.Count(q => q.Status == ResponseStatus.Answered))).ToArray();

    public static string Reference(ChallengeQuestion question) => $"{question.Snapshot.Code}.v{question.Snapshot.Version}";
    public static IEnumerable<Option> Chosen(ChallengeQuestion item) =>
        (item.Snapshot.Definition.Type == QuestionType.PriorityRanking ? item.Selected.Take(1) : item.Selected)
        .Select(id => item.Snapshot.Definition.Options.Single(o => o.Id == id));
}
