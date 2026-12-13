using SoulChallenge.Domain;

namespace SoulChallenge.Application;

public sealed class ResponseInterpretationService
{
    private static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        ["OPEN"] = "transparency", ["PRIV"] = "privacy", ["IMPACT"] = "possible impact", ["TIMING"] = "timing or readiness",
        ["CONTEXT"] = "context", ["DUTY"] = "commitments or responsibility", ["FAIR"] = "fairness", ["CARE"] = "empathy or support",
        ["DIALOG"] = "communication", ["BOUND"] = "boundaries", ["AUTON"] = "autonomy", ["REPAIR"] = "corrective action",
        ["EVID"] = "evidence or verification", ["REFLECT"] = "reflection", ["SPACE"] = "time or personal space",
        ["LOYAL"] = "loyalty", ["COMP"] = "compromise", ["SELF"] = "personal interests or needs", ["SAFETY"] = "safety",
        ["GROWTH"] = "learning or change", ["UNCERTAIN"] = "uncertainty"
    };

    public static ResponseEvidence Evidence(ChallengeQuestion item)
    {
        var q = item.Snapshot.Definition;
        var choices = item.Selected.Select(id => q.Options.Single(o => o.Id == id)).ToArray();
        var topics = (q.Type == QuestionType.PriorityRanking ? choices.Take(1) : choices)
            .Where(o => !o.Exclusive && o.Tag is not null && Labels.ContainsKey(o.Tag))
            .Select(o => Labels[o.Tag!]).Distinct(StringComparer.Ordinal).ToArray();
        var context = q.Type switch
        {
            QuestionType.PriorityRanking => "The full order is retained. Interpretation describes the first-ranked option.",
            QuestionType.YesNo => "This records a stance on this item only.",
            QuestionType.Likert => "This records the selected scale response to this statement only.",
            QuestionType.Reflection => "This records a topic the participant selected for reflection.",
            _ => "This records a preference in the presented hypothetical scenario."
        };
        return new(AssessmentAnalysisService.Reference(item), q.Category, q.Type, q.Text, item.Selected, choices.Select(o => o.Text).ToArray(), topics, context);
    }

    public static Observation Interpret(ResponseEvidence item)
    {
        var text = item.Type switch
        {
            QuestionType.YesNo or QuestionType.Likert => $"The selected response to this statement was “{item.Options[0]}”",
            QuestionType.Reflection => $"The chosen reflection topic was “{item.Options[0]}”",
            QuestionType.PriorityRanking => $"The first-ranked option was “{item.Options[0]}”",
            _ when item.Priorities.Length > 0 => $"The selected response considered {string.Join(", ", item.Priorities)} in this scenario.",
            _ => "The participant selected none of the listed considerations for this scenario."
        };
        return new(text, [item.Reference], item.Context, "What circumstances would change your preferred approach?");
    }
}

public sealed class ResponseConsistencyService : IResponseConsistencyService
{
    public Observation[] Compare(IReadOnlyList<ChallengeQuestion> items)
    {
        var answered = items.Where(x => x.Status == ResponseStatus.Answered &&
            x.Snapshot.Definition.Options.Any(o => x.Selected.Contains(o.Id) && !o.Exclusive && o.Tag is not ("UNCERTAIN" or "DEPENDS" or null))).ToArray();
        var observations = new List<Observation>();
        for (var i = 1; i < answered.Length && observations.Count < 6; i++)
        {
            var later = answered[i];
            var earlier = answered.Take(i).LastOrDefault(q => AdaptiveQuestionEngine.Related(q.Snapshot, later.Snapshot));
            if (earlier is null) continue;
            var themes = (earlier.Snapshot.Definition.Themes ?? []).Intersect(later.Snapshot.Definition.Themes ?? [], StringComparer.Ordinal);
            observations.Add(new($"These answered items explore a shared theme: {string.Join("; ", themes)}.",
                [AssessmentAnalysisService.Reference(earlier), AssessmentAnalysisService.Reference(later)],
                "The situations and available choices differ. A response can depend on the circumstances.",
                "What circumstances would change your preferred approach?"));
        }
        return observations.ToArray();
    }
}
