using SoulChallenge.Domain;

namespace SoulChallenge.Application;

public sealed class SoulSummaryGenerationService
{
    private static readonly BilingualText Limits = new(
        "This summary describes choices in hypothetical scenarios. Coverage depends on the questions presented and answered. These original items are unvalidated, and the findings cannot establish actual behaviour or personal traits.",
        "സാങ്കൽപ്പിക സാഹചര്യങ്ങളിലെ തിരഞ്ഞെടുപ്പുകളാണ് ഈ സംഗ്രഹം വിവരിക്കുന്നത്. ഏതെല്ലാം ചോദ്യങ്ങൾ ലഭിച്ചുവെന്നും അവയിൽ എത്രയെണ്ണത്തിന് ഉത്തരം നൽകിയെന്നും അനുസരിച്ചാണ് വിലയിരുത്തൽ. ഈ ചോദ്യങ്ങൾക്ക് ശാസ്ത്രീയ സാധൂകരണം ലഭിച്ചിട്ടില്ല. യഥാർഥ പെരുമാറ്റമോ വ്യക്തിഗുണങ്ങളോ ഇതിൽനിന്ന് ഉറപ്പിക്കാനാവില്ല.");

    public static readonly IReadOnlyDictionary<AssessmentDimension, BilingualText> Names =
        new Dictionary<AssessmentDimension, BilingualText>
        {
            [AssessmentDimension.HonestyIntegrity] = new("Honesty and integrity", "സത്യസന്ധതയും നിഷ്ഠയും"),
            [AssessmentDimension.LoyaltyCommitment] = new("Loyalty and commitment", "വിശ്വസ്തതയും പ്രതിബദ്ധതയും"),
            [AssessmentDimension.TrustTransparency] = new("Trust and transparency", "വിശ്വാസവും തുറന്ന സമീപനവും"),
            [AssessmentDimension.SelfControlDecisions] = new("Self-control and decisions", "ആത്മനിയന്ത്രണവും തീരുമാനങ്ങളും"),
            [AssessmentDimension.EmotionalMaturity] = new("Emotional maturity", "വൈകാരിക പക്വത"),
            [AssessmentDimension.EmpathyRespect] = new("Empathy and respect", "സഹാനുഭൂതിയും ബഹുമാനവും"),
            [AssessmentDimension.Accountability] = new("Accountability", "ഉത്തരവാദിത്തം ഏറ്റെടുക്കൽ"),
            [AssessmentDimension.RelationshipValues] = new("Relationship values", "ബന്ധങ്ങളിലെ മൂല്യങ്ങൾ")
        };

    private static readonly IReadOnlyDictionary<string, BilingualText> Priorities = new Dictionary<string, BilingualText>
    {
        ["OPEN"] = new("openness", "തുറന്നുപറയൽ"), ["PRIV"] = new("privacy", "സ്വകാര്യത"),
        ["IMPACT"] = new("consequences for others", "മറ്റുള്ളവർക്കുണ്ടാകുന്ന പ്രത്യാഘാതങ്ങൾ"),
        ["TIMING"] = new("timing and readiness", "ഉചിതമായ സമയവും തയ്യാറെടുപ്പും"),
        ["CONTEXT"] = new("the circumstances", "സാഹചര്യങ്ങൾ"), ["DUTY"] = new("shared responsibilities", "പങ്കിട്ട ഉത്തരവാദിത്തങ്ങൾ"),
        ["FAIR"] = new("fair treatment", "നീതിപൂർവമായ സമീപനം"), ["CARE"] = new("care and support", "കരുതലും പിന്തുണയും"),
        ["DIALOG"] = new("direct conversation", "നേരിട്ടുള്ള സംഭാഷണം"), ["BOUND"] = new("personal boundaries", "വ്യക്തിപരമായ പരിധികൾ"),
        ["AUTON"] = new("freedom to choose", "തിരഞ്ഞെടുക്കാനുള്ള സ്വാതന്ത്ര്യം"), ["REPAIR"] = new("making things right", "തെറ്റ് തിരുത്തൽ"),
        ["EVID"] = new("checking the facts", "വസ്തുതകൾ പരിശോധിക്കൽ"), ["REFLECT"] = new("reflection", "ആലോചിച്ചുനോക്കൽ"),
        ["SPACE"] = new("time and personal space", "സമയവും വ്യക്തിപരമായ ഇടവും"), ["LOYAL"] = new("loyalty", "വിശ്വസ്തത"),
        ["COMP"] = new("finding a compromise", "ഒത്തുതീർപ്പ് കണ്ടെത്തൽ"), ["SELF"] = new("personal needs", "സ്വന്തം ആവശ്യങ്ങൾ"),
        ["SAFETY"] = new("safety", "സുരക്ഷ"), ["GROWTH"] = new("learning and change", "പഠനവും മാറ്റവും")
    };

    public SoulSummary Generate(IReadOnlyList<ChallengeQuestion> history)
    {
        var items = history.Where(x => x.Snapshot.Definition.V3 is not null).ToArray();
        var answered = items.Where(q => q.Status == ResponseStatus.Answered)
            .Select(q => new Item(q, AdaptiveAssessmentEngine.SelectedTags(q).ToArray())).ToArray();
        var coverage = AdaptiveAssessmentEngine.Dimensions.Select(d => new AssessmentCoverage(d,
            items.Count(q => q.Snapshot.Definition.V3!.Primary == d), answered.Count(q => q.Meta.Primary == d))).ToArray();
        var recurring = Patterns(answered);
        var supported = recurring.Where(p => p.Items >= 3 && p.Contexts >= 2).Take(5).ToArray();
        var dimensions = coverage.Select(d => DimensionFinding(d, answered.Where(q => q.Meta.Primary == d.Dimension).ToArray())).ToArray();
        var comparisons = Compare(answered);
        var strengths = supported.Take(3).Select(p => new SummaryFinding("ExpressedStrength",
            new($"You repeatedly considered {p.Label.En} when weighing alternatives in these scenarios.",
                $"ഈ സാഹചര്യങ്ങളിൽ വിവിധ വഴികൾ ആലോചിക്കുമ്പോൾ {p.Label.Ml} നിങ്ങൾ ആവർത്തിച്ച് പരിഗണിച്ചു."), p.References)).ToArray();
        var clarification = dimensions.Where(d => d.Kind == "LimitedEvidence").ToArray();
        var name = supported.FirstOrDefault()?.Label;
        var title = name is null ? new BilingualText("Soul Summary", "Soul Summary") :
            new BilingualText($"Soul Summary — {name.En}", $"Soul Summary — {name.Ml}");
        var executive = Executive(supported, answered.Length, comparisons);
        var conclusion = supported.Length == 0
            ? new BilingualText("The responses offer starting points to discuss. A shared pattern needs more answers across different situations.",
                "സംഭാഷണത്തിന് തുടക്കമിടാൻ ഈ ഉത്തരങ്ങൾ സഹായിക്കും. പൊതുവായൊരു മുൻഗണന തിരിച്ചറിയാൻ വ്യത്യസ്ത സാഹചര്യങ്ങളിലെ കൂടുതൽ ഉത്തരങ്ങൾ വേണം.")
            : new BilingualText(
                $"Across the situations answered, {Join(supported.Take(3).Select(p => p.Label.En), "and")} came up repeatedly. The strongest evidence describes how you weighed these choices. Further discussion can explore when a different priority would come first.",
                $"ഉത്തരം നൽകിയ സാഹചര്യങ്ങളിൽ {string.Join(", ", supported.Take(3).Select(p => p.Label.Ml))} എന്നിവ ആവർത്തിച്ച് പരിഗണിക്കപ്പെട്ടു. ഈ തിരഞ്ഞെടുപ്പുകൾ എങ്ങനെ വിലയിരുത്തിയെന്നതാണ് ഉത്തരങ്ങൾ വ്യക്തമാക്കുന്നത്. മറ്റൊരു മുൻഗണന എപ്പോൾ പ്രധാനമാകും എന്ന് ചർച്ച ചെയ്യാം.");
        return new(title, executive, conclusion, Limits, coverage, recurring, dimensions, strengths, comparisons, clarification,
            Reflections(supported, comparisons, answered));
    }

    public static ResponseEvidence Evidence(ChallengeQuestion q)
    {
        var source = ResponseInterpretationService.Evidence(q);
        var meta = q.Snapshot.Definition.V3!;
        return source with
        {
            Priorities = AdaptiveAssessmentEngine.SelectedTags(q).Select(tag => Priorities[tag].En).ToArray(),
            Context = meta.Context,
            Primary = meta.Primary,
            Secondary = meta.Secondary,
            Related = q.Snapshot.Definition.RelatedIds,
            MalayalamPrompt = meta.Malayalam,
            MalayalamOptions = q.Selected.Select(id => q.Snapshot.Definition.Options.Single(o => o.Id == id).Malayalam!).ToArray(),
            Limitation = meta.Limitation
        };
    }

    private static ValuePattern[] Patterns(IEnumerable<Item> items) => items.SelectMany(q => q.Tags.Select(t => (Tag: t, Item: q)))
        .GroupBy(x => x.Tag, StringComparer.Ordinal)
        .Select(g => new ValuePattern(g.Key, Priorities[g.Key], g.Count(), g.Select(x => x.Item.Meta.Context).Distinct().Count(),
            g.Select(x => x.Item.Reference).ToArray()))
        .OrderByDescending(x => x.Items).ThenByDescending(x => x.Contexts).ThenBy(x => x.Priority, StringComparer.Ordinal).ToArray();

    private static SummaryFinding DimensionFinding(AssessmentCoverage coverage, Item[] relevant)
    {
        var name = Names[coverage.Dimension];
        var recurring = Patterns(relevant).FirstOrDefault(p => p.Items >= 3 && p.Contexts >= 2);
        if (recurring is null)
            return new("LimitedEvidence", new(
                $"{name.En} had {coverage.Answered} of {coverage.Presented} items answered. A recurring priority needs support in at least three answers across different settings.",
                $"{name.Ml} എന്ന വിഷയത്തിൽ {coverage.Presented} ചോദ്യങ്ങളിൽ {coverage.Answered} എണ്ണത്തിന് ഉത്തരം ലഭിച്ചു. ആവർത്തിക്കുന്ന മുൻഗണന തിരിച്ചറിയാൻ വ്യത്യസ്ത സാഹചര്യങ്ങളിലെ കുറഞ്ഞത് മൂന്ന് ഉത്തരങ്ങൾ വേണം."),
                relevant.Select(q => q.Reference).ToArray());
        return new("RecurringDimensionPriority", new(
            $"In {name.En.ToLowerInvariant()}, {recurring.Label.En} was a recurring consideration in {recurring.Items} answers across {recurring.Contexts} settings.",
            $"{name.Ml} എന്ന വിഷയത്തിൽ {recurring.Contexts} സാഹചര്യങ്ങളിലെ {recurring.Items} ഉത്തരങ്ങളിൽ {recurring.Label.Ml} ആവർത്തിച്ച് പരിഗണിക്കപ്പെട്ടു."),
            recurring.References);
    }

    private static SummaryFinding[] Compare(Item[] items)
    {
        var output = new List<SummaryFinding>();
        foreach (var related in items.GroupBy(x => x.Meta.Principle))
        {
            var pairs = from later in related.Where(x => x.Meta.Phase == QuestionPhase.Comparison || x.Meta.Phase == QuestionPhase.Clarification)
                        from earlier in related
                        where earlier.Question.Position < later.Question.Position && earlier.Meta.Context != later.Meta.Context &&
                            ((later.Question.Snapshot.Definition.RelatedIds?.Contains(earlier.Question.Snapshot.Code) ?? false) ||
                             (earlier.Question.Snapshot.Definition.RelatedIds?.Contains(later.Question.Snapshot.Code) ?? false))
                        orderby earlier.Tags.Length > 0 && later.Tags.Length > 0 descending, earlier.Question.Position descending
                        select (earlier, later);
            if (pairs.FirstOrDefault() is not { earlier: { } a, later: { } b }) continue;
            var refs = new[] { a.Reference, b.Reference };
            var same = a.Tags.Intersect(b.Tags).FirstOrDefault();
            if (same is not null)
            {
                var label = Priorities[same];
                output.Add(new("AlignedExpressedPriorities", new($"Both related choices made room for {label.En} even though the settings differed.",
                    $"സാഹചര്യങ്ങൾ വ്യത്യസ്തമായിരുന്നെങ്കിലും ബന്ധപ്പെട്ട രണ്ട് ഉത്തരങ്ങളിലും {label.Ml} പരിഗണിക്കപ്പെട്ടു."), refs));
            }
            else if (a.Tags.FirstOrDefault() is { } first && b.Tags.FirstOrDefault() is { } second)
            {
                var one = Priorities[first];
                var two = Priorities[second];
                var kind = (first, second) is ("PRIV", "OPEN") or ("OPEN", "PRIV") or ("DUTY", "AUTON") or ("AUTON", "DUTY")
                    ? "CompetingPriorities" : "ContextDependentDifference";
                output.Add(new(kind, new(
                    $"One choice gave weight to {one.En}. In a related but different setting, {two.En} came first. Consider which details changed the decision.",
                    $"ഒരു ഉത്തരത്തിൽ {one.Ml} പ്രധാനമായി. സമാനമായ മറ്റൊരു സാഹചര്യത്തിൽ {two.Ml} മുന്നിലെത്തി. തീരുമാനത്തെ മാറ്റിയ സാഹചര്യങ്ങൾ എന്തൊക്കെയെന്ന് ആലോചിക്കുക."), refs));
            }
            else
            {
                var selected = new[] { a, b }.Where(x => x.Question.Snapshot.Definition.Type == QuestionType.YesNo)
                    .Select(SoulSummaryGenerationService.Stance).ToArray();
                output.Add(new(selected.Length > 0 ? "FurtherClarificationSuggested" : "LimitedEvidence",
                    new($"These related scenarios leave room for clarification. {string.Join(" ", selected.Select(v => v.En))}".TrimEnd(),
                        $"ഈ ബന്ധപ്പെട്ട സാഹചര്യങ്ങളെക്കുറിച്ച് കൂടുതൽ ചർച്ച ചെയ്യാം. {string.Join(" ", selected.Select(v => v.Ml))}".TrimEnd()), refs));
            }
        }
        return output.Take(6).ToArray();
    }

    private static BilingualText Stance(Item item)
    {
        var q = item.Question.Snapshot.Definition;
        var selected = q.Options.Single(o => item.Question.Selected.Contains(o.Id));
        return new($"For the statement in {item.Reference}, you selected “{selected.Text}”",
            $"{item.Reference} എന്ന ചോദ്യത്തിന് “{selected.Malayalam}” എന്ന മറുപടിയാണ് നിങ്ങൾ തിരഞ്ഞെടുത്തത്.");
    }

    private static BilingualText Executive(ValuePattern[] supported, int answered, SummaryFinding[] comparisons)
    {
        if (supported.Length == 0) return new(
            $"You answered {answered} scenarios. The available choices offer individual reflection points. Recurring priorities need more evidence spanning different settings.",
            $"{answered} സാഹചര്യങ്ങൾക്ക് നിങ്ങൾ ഉത്തരം നൽകി. ഓരോ തിരഞ്ഞെടുപ്പും ചിന്തിക്കാനുള്ള അവസരമാണ്. ആവർത്തിക്കുന്ന മുൻഗണനകൾ കണ്ടെത്താൻ വ്യത്യസ്ത സാഹചര്യങ്ങളിൽനിന്നുള്ള കൂടുതൽ ഉത്തരങ്ങൾ വേണം.");
        var first = supported[0];
        var second = supported.ElementAtOrDefault(1);
        var next = second is null ? new BilingualText("", "") :
            new($" You also returned to {second.Label.En} in {second.Items} different answers.",
                $" {second.Items} വ്യത്യസ്ത ഉത്തരങ്ങളിൽ {second.Label.Ml} വീണ്ടും പരിഗണിക്കപ്പെട്ടു.");
        var contrast = comparisons.FirstOrDefault(c => c.Kind is "CompetingPriorities" or "ContextDependentDifference")?.Text;
        return new(
            $"Across {first.Items} answers in {first.Contexts} settings, you repeatedly gave weight to {first.Label.En}.{next.En}{(contrast is null ? "" : " " + contrast.En)}",
            $"{first.Contexts} സാഹചര്യങ്ങളിലെ {first.Items} ഉത്തരങ്ങളിൽ {first.Label.Ml} നിങ്ങൾ ആവർത്തിച്ച് പരിഗണിച്ചു.{next.Ml}{(contrast is null ? "" : " " + contrast.Ml)}");
    }

    private static SummaryFinding[] Reflections(ValuePattern[] supported, SummaryFinding[] comparisons, Item[] answers)
    {
        var questions = supported.Take(3).Select(p => new SummaryFinding("ReflectionQuestion",
            new($"When would {p.Label.En} matter less than it did in these choices?",
                $"ഏതു സാഹചര്യത്തിലാണ് ഈ ഉത്തരങ്ങളിലേതിനേക്കാൾ {p.Label.Ml} കുറച്ച് പ്രധാനമാകുക?"), p.References)).ToList();
        if (comparisons.FirstOrDefault(x => x.Kind is "CompetingPriorities" or "ContextDependentDifference") is { } comparison)
            questions.Add(new("ReflectionQuestion", new("What change to either scenario would make you switch your preferred response?",
                "ഈ രണ്ടു സാഹചര്യങ്ങളിൽ എന്ത് മാറ്റമുണ്ടായാൽ നിങ്ങൾ മറ്റൊരു മറുപടി തിരഞ്ഞെടുക്കും?"), comparison.References));
        if (answers.LastOrDefault(a => a.Meta.Phase == QuestionPhase.Reflection) is { } final)
        {
            var q = final.Question.Snapshot.Definition.Options.Single(o => final.Question.Selected.Contains(o.Id));
            questions.Add(new("ReflectionQuestion", new($"What small step would help you practise the topic you chose: {q.Text}",
                $"തിരഞ്ഞെടുത്ത വിഷയം പരിശീലിക്കാൻ ഏതു ചെറിയ ചുവടാണ് സഹായിക്കുക? {q.Malayalam}"), [final.Reference]));
        }
        if (questions.Count < 2) questions.Add(new("ReflectionQuestion", new("What detail would you want to understand before making a similar decision?",
            "സമാനമായൊരു തീരുമാനം എടുക്കുന്നതിനു മുമ്പ് എന്താണ് കൂടുതൽ മനസ്സിലാക്കാൻ ആഗ്രഹിക്കുന്നത്?"), answers.Take(1).Select(a => a.Reference).ToArray()));
        if (questions.Count < 2) questions.Add(new("ReflectionQuestion", new("Which topic would you like to discuss in a different setting?",
            "മറ്റൊരു സാഹചര്യത്തിൽ ഏതു വിഷയമാണ് ചർച്ച ചെയ്യാൻ ആഗ്രഹിക്കുന്നത്?"), []));
        return questions.Take(5).ToArray();
    }

    private static string Join(IEnumerable<string> values, string and)
    {
        var parts = values.ToArray();
        return parts.Length == 1 ? parts[0] : $"{string.Join(", ", parts[..^1])} {and} {parts[^1]}";
    }

    private sealed record Item(ChallengeQuestion Question, string[] Tags)
    {
        public V3Question Meta => Question.Snapshot.Definition.V3!;
        public string Reference => AssessmentAnalysisService.Reference(Question);
    }
}
