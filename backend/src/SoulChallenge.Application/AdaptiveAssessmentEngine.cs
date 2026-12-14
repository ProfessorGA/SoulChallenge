using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using SoulChallenge.Domain;

namespace SoulChallenge.Application;

public sealed class AdaptiveAssessmentEngine
{
    public const int Length = 30;
    public static readonly AssessmentDimension[] Dimensions = Enum.GetValues<AssessmentDimension>();
    public static readonly (string Principle, QuestionType Type)[] Comparisons =
    [
        ("standards", QuestionType.SituationalJudgement),
        ("privacy", QuestionType.YesNo),
        ("fairness", QuestionType.MultipleSelection),
        ("freedom", QuestionType.SingleChoice),
        ("repair", QuestionType.SingleChoice),
        ("horizon", QuestionType.SituationalJudgement)
    ];
    private static readonly QuestionType[] CoreMix = [QuestionType.SingleChoice, QuestionType.SingleChoice, QuestionType.SingleChoice,
        QuestionType.MultipleSelection, QuestionType.MultipleSelection, QuestionType.YesNo, QuestionType.YesNo, QuestionType.PriorityRanking];
    private static readonly QuestionType[] AdaptiveMix = [QuestionType.SituationalJudgement, QuestionType.SituationalJudgement,
        QuestionType.SingleChoice, QuestionType.MultipleSelection, QuestionType.YesNo];
    private static readonly QuestionType[] ClarificationMix = [QuestionType.SingleChoice, QuestionType.PriorityRanking];

    public void Validate(IReadOnlyList<QuestionSnapshot> pool) => Plan(new byte[32], pool);

    public QuestionSnapshot Select(byte[] seed, bool adaptive, IReadOnlyCollection<Category> focus,
        IReadOnlyList<QuestionSnapshot> pool, IReadOnlyList<ChallengeQuestion> history,
        IReadOnlyDictionary<string, int>? recent = null, IReadOnlySet<string>? excluded = null)
    {
        if (seed.Length != 32 || history.Count >= Length) throw Unavailable();
        var slot = Plan(seed, pool)[history.Count];
        var used = history.Select(q => q.Snapshot.Code).ToHashSet(StringComparer.Ordinal);
        var answered = history.Where(x => x.Status == ResponseStatus.Answered).ToArray();
        var priorities = answered.TakeLast(5).SelectMany(SelectedTags).ToHashSet(StringComparer.Ordinal);
        var answeredDimensions = answered.GroupBy(x => x.Snapshot.Definition.V3!.Primary).ToDictionary(g => g.Key, g => g.Count());
        var secondaryCoverage = answered.SelectMany(x => x.Snapshot.Definition.V3!.Secondary)
            .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var next = pool.Where(q => slot.Accepts(q) && !used.Contains(q.Code) && excluded?.Contains(q.Code) != true)
            .OrderByDescending(q => slot.Phase is QuestionPhase.Adaptive or QuestionPhase.Comparison or QuestionPhase.Clarification &&
                adaptive ? ContextualFit(q, answered, priorities) : 0)
            .ThenBy(q => slot.Phase == QuestionPhase.Core ? 0 : answeredDimensions.GetValueOrDefault(q.Definition.V3!.Primary))
            .ThenBy(q => q.Definition.V3!.Secondary.Sum(x => secondaryCoverage.GetValueOrDefault(x)))
            .ThenByDescending(q => focus.Contains(q.Definition.Category))
            .ThenBy(q => recent?.GetValueOrDefault(q.Code) ?? 0)
            .ThenBy(q => Key(seed, history.Count + 1, q.Code))
            .ThenBy(q => q.Code, StringComparer.Ordinal)
            .FirstOrDefault() ?? throw Unavailable();
        if (next.Definition.Type == QuestionType.YesNo) return next;
        var options = next.Definition.Options.OrderBy(x => x.Exclusive)
            .ThenBy(x => Key(seed, history.Count + 1, next.Code + "/" + x.Id)).ToArray();
        return next with { Definition = next.Definition with { Options = options } };
    }

    public static IEnumerable<string> SelectedTags(ChallengeQuestion item)
    {
        var definition = item.Snapshot.Definition;
        var selected = definition.Type == QuestionType.PriorityRanking ? item.Selected.Take(1) : item.Selected;
        return definition.Options.Where(x => !x.Exclusive && selected.Contains(x.Id)).Select(x => x.Tag)
            .OfType<string>().Where(tag => tag is not ("YES" or "NO" or "DEPENDS" or "UNCERTAIN")).Distinct(StringComparer.Ordinal);
    }

    private static int ContextualFit(QuestionSnapshot question, ChallengeQuestion[] answers, HashSet<string> tags)
    {
        var definition = question.Definition;
        var comparison = answers.Count(a =>
            a.Snapshot.Definition.V3!.Context != definition.V3!.Context &&
            ((definition.RelatedIds?.Contains(a.Snapshot.Code, StringComparer.Ordinal) ?? false) ||
             a.Snapshot.Definition.V3!.Principle == definition.V3.Principle));
        return 3 * Math.Min(comparison, 3) + definition.Options.Count(o => o.Tag is not null && tags.Contains(o.Tag));
    }

    private static Slot[] Plan(byte[] seed, IReadOnlyList<QuestionSnapshot> pool)
    {
        var slots = new List<Slot>(Length);
        var order = Dimensions.OrderBy(d => Key(seed, 0, d.ToString())).ToArray();
        var remaining = CoreMix.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        foreach (var d in order)
            slots.Add(new(QuestionPhase.Core, QuestionType.SituationalJudgement, d));

        bool AssignCore(int index)
        {
            if (index == order.Length) return true;
            var d = order[index];
            foreach (var type in remaining.Keys.OrderBy(t => Key(seed, index, t.ToString())))
            {
                if (remaining[type] == 0) continue;
                var slot = new Slot(QuestionPhase.Core, type, d);
                if (!pool.Any(slot.Accepts)) continue;
                remaining[type]--;
                slots.Add(slot);
                if (AssignCore(index + 1)) return true;
                slots.RemoveAt(slots.Count - 1);
                remaining[type]++;
            }
            return false;
        }

        if (!AssignCore(0)) throw Unavailable();
        var core = slots.OrderBy(s => Key(seed, 1, $"{s.Dimension}/{s.Type}")).ToArray();
        slots.Clear();
        slots.AddRange(core);
        slots.AddRange(AdaptiveMix.Select(t => new Slot(QuestionPhase.Adaptive, t)).OrderBy(s => Key(seed, 2, s.Type.ToString())));
        slots.AddRange(Comparisons.Select(x => new Slot(QuestionPhase.Comparison, x.Type, Principle: x.Principle))
            .OrderBy(s => Key(seed, 3, s.Principle!)));
        slots.AddRange(ClarificationMix.Select(t => new Slot(QuestionPhase.Clarification, t)).OrderBy(s => Key(seed, 4, s.Type.ToString())));
        slots.Add(new(QuestionPhase.Reflection, QuestionType.Reflection));
        if (slots.GroupBy(s => s).Any(g => pool.Count(g.Key.Accepts) < g.Count())) throw Unavailable();
        return slots.ToArray();
    }

    private static ulong Key(byte[] seed, int position, string value) =>
        BinaryPrimitives.ReadUInt64BigEndian(HMACSHA256.HashData(seed, Encoding.UTF8.GetBytes($"{position}/{value}")));

    private static QuestionConfigurationException Unavailable() =>
        new("The active V3 bank cannot supply the required dimensions, phases and formats for a 30-question assessment.");

    private sealed record Slot(QuestionPhase Phase, QuestionType Type, AssessmentDimension? Dimension = null, string? Principle = null)
    {
        public bool Accepts(QuestionSnapshot snapshot) =>
            snapshot.BankVersion == BankVersions.V3 && snapshot.Definition.V3 is { } meta &&
            snapshot.Definition.Type == Type && meta.Phase == Phase &&
            (Dimension is null || Dimension == meta.Primary) && (Principle is null || Principle == meta.Principle);
    }
}
