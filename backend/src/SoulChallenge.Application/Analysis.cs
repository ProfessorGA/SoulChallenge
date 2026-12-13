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
    byte[] Pdf(Challenge challenge, AnalysisReport report, IReadOnlyList<ChallengeQuestion> questions, IReadOnlyList<ReportRevision> revisions);
}

public sealed class AssessmentAnalysisService : IAssessmentScoringService, IResponseConsistencyService, IAssessmentAnalysisService
{
    private const string Limits = "Hypothetical choices describe expressed preferences in specific contexts. Context, question selection and missing responses limit interpretation.";
    public Dimension[] Score(IReadOnlyList<ChallengeQuestion> items, int threshold) =>
        Enum.GetValues<Category>().Select(category =>
        {
            var presented = items.Where(x => x.Snapshot.Definition.Category == category).ToArray();
            var answered = presented.Where(x => x.Status == ResponseStatus.Answered).ToArray();
            var values = answered.Select(x => Chosen(x).Where(o => o.Index.HasValue).Select(o => o.Index!.Value).ToArray())
                .Where(x => x.Length > 0).Select(x => x.Average()).ToArray();
            return new Dimension(category, presented.Length, answered.Length,
                values.Length >= threshold ? (int)Math.Round(values.Average()) : null);
        }).ToArray();

    public Observation[] Compare(IReadOnlyList<ChallengeQuestion> items) =>
        items.Where(x => x.Status == ResponseStatus.Answered && x.Snapshot.Definition.Group is not null)
            .GroupBy(x => x.Snapshot.Definition.Group)
            .SelectMany(group => group.Zip(group.Skip(1)))
            .Select(pair => (First: pair.First, Second: pair.Second, A: Chosen(pair.First).FirstOrDefault()?.Theme, B: Chosen(pair.Second).FirstOrDefault()?.Theme))
            .Where(x => x.A is not null && x.B is not null)
            .Select(x => new Observation(x.A == x.B ? $"Both scenarios included an emphasis on {x.A}." :
                $"One scenario emphasized {x.A}, while another emphasized {x.B}.",
                [Reference(x.First), Reference(x.Second)],
                "The scenarios differ and may invite different priorities.",
                "What details would change which priority you consider first?")).ToArray();

    public ReportContent Analyse(IReadOnlyList<ChallengeQuestion> items, int threshold) =>
        new(items.Count(x => x.Status == ResponseStatus.Answered), items.Count(x => x.Status == ResponseStatus.Skipped),
            items.Count(x => x.Status == ResponseStatus.TimedOut), Score(items, threshold),
            items.Where(x => x.Status == ResponseStatus.Answered).Select(x => new Observation(
                $"In this scenario, the selected response emphasized {string.Join(", ", Chosen(x).Select(o => o.Theme).Distinct())}.",
                [Reference(x)], "This observation applies to the presented situation.",
                "Which fact in the scenario mattered most to your choice?")).ToArray(), Compare(items), Limits, "1.0");

    public static string Reference(ChallengeQuestion question) => $"{question.Snapshot.Code}.v{question.Snapshot.Version}";
    public static IEnumerable<Option> Chosen(ChallengeQuestion item) =>
        (item.Snapshot.Definition.Type == QuestionType.PriorityRanking ? item.Selected.Take(1) : item.Selected)
        .Select(id => item.Snapshot.Definition.Options.Single(o => o.Id == id));
}
