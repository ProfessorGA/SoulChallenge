using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using SoulChallenge.Domain;

namespace SoulChallenge.Application;

public sealed class QuestionConfigurationException(string message) : Exception(message);

public sealed class AdaptiveQuestionEngine
{
    public static readonly Category[] General = [Category.HonestyAndCredit, Category.SelfControlAndCompetingIncentives,
        Category.Accountability, Category.Empathy, Category.SelfInterestAndFairness, Category.EmotionalMaturity, Category.SocialInfluenceAndIndependence];
    public static readonly Category[] Relationship = [Category.LoyaltyAndCommitment, Category.RelationshipBoundaries,
        Category.PrivacyAndTransparency, Category.TrustAndReliability, Category.JealousyAndPersonalFreedom, Category.ForgivenessAndRepair];
    public static readonly Category[] Categories = [..General, ..Relationship, Category.ContextAndConsistency, Category.FinalSelfReflection];
    public static readonly IReadOnlyDictionary<QuestionType, int> StandardFormats = new Dictionary<QuestionType, int>
    {
        [QuestionType.SituationalJudgement] = 6, [QuestionType.SingleChoice] = 3, [QuestionType.MultipleSelection] = 2,
        [QuestionType.YesNo] = 2, [QuestionType.PriorityRanking] = 1, [QuestionType.Reflection] = 1
    };

    private const int Context = 13;
    private const int Reflection = 14;
    private const int TypeCount = 7;
    private static readonly IReadOnlyDictionary<string, string[]> TagThemes = new Dictionary<string, string[]>
    {
        ["OPEN"] = ["Transparency and privacy", "Evidence, context and emotion"],
        ["PRIV"] = ["Transparency and privacy", "Care, boundaries and autonomy"],
        ["BOUND"] = ["Care, boundaries and autonomy", "Transparency and privacy"],
        ["AUTON"] = ["Care, boundaries and autonomy", "Fairness and group influence"],
        ["FAIR"] = ["Fairness and group influence"],
        ["DUTY"] = ["Commitments and changes", "Accountability, trust and repair"],
        ["LOYAL"] = ["Commitments and changes"],
        ["COMP"] = ["Commitments and changes", "Care, boundaries and autonomy"],
        ["CARE"] = ["Care, boundaries and autonomy"],
        ["REPAIR"] = ["Accountability, trust and repair"],
        ["EVID"] = ["Evidence, context and emotion", "Accountability, trust and repair"],
        ["TIMING"] = ["Evidence, context and emotion"],
        ["CONTEXT"] = ["Evidence, context and emotion", "Commitments and changes"],
        ["DIALOG"] = ["Care, boundaries and autonomy", "Commitments and changes"],
        ["SPACE"] = ["Care, boundaries and autonomy", "Evidence, context and emotion"],
        ["IMPACT"] = ["Fairness and group influence", "Accountability, trust and repair"],
        ["REFLECT"] = ["Evidence, context and emotion"],
        ["SELF"] = ["Care, boundaries and autonomy", "Fairness and group influence"],
        ["SAFETY"] = ["Care, boundaries and autonomy", "Accountability, trust and repair"],
        ["GROWTH"] = ["Accountability, trust and repair", "Evidence, context and emotion"]
    };

    public QuestionSnapshot Select(byte[] seed, int count, bool adaptive, IReadOnlyCollection<Category> focus,
        IReadOnlyList<QuestionSnapshot> bank, IReadOnlyList<ChallengeQuestion> history,
        IReadOnlyDictionary<string, int>? recentUse = null, IReadOnlySet<string>? excludedFinalCodes = null)
    {
        if (seed.Length != 32 || count is < 5 or > 25 || history.Count >= count)
            throw Unavailable();
        var plan = new Feasibility(count, history);
        var position = history.Count + 1;
        var used = history.Select(q => q.Snapshot.Code).ToHashSet(StringComparer.Ordinal);
        var answered = history.Where(q => q.Status == ResponseStatus.Answered).ToArray();
        var previous = history.LastOrDefault();
        var branching = adaptive && position is >= 5 and <= 8 && previous?.Status == ResponseStatus.Answered;
        var previousThemes = branching
            ? SelectedTags(previous!).SelectMany(tag => TagThemes.GetValueOrDefault(tag) ?? []).ToHashSet(StringComparer.Ordinal)
            : [];
        var potential = bank.Where(q => q.BankVersion == BankVersions.V2 && !used.Contains(q.Code))
            .Select(q => new Candidate(q, Array.IndexOf(Categories, q.Definition.Category))).Where(q => q.Category >= 0)
            .ToArray();
        plan.Load(potential);

        var candidates = potential.Where(q =>
                plan.Allowed(q.Category, q.Type) &&
                (q.Category != Context || q.Neutral || answered.Any(a => Related(a.Snapshot, q.Question))) &&
                (position != count || excludedFinalCodes?.Contains(q.Question.Code) != true))
            .OrderBy(q => position is >= 5 and <= 8 && branching && plan.Coverage(q.Category) < 2 &&
                (previousThemes.Overlaps(q.Question.Definition.Themes ?? []) || Related(previous!.Snapshot, q.Question)) ? 0 : 1)
            .ThenBy(q => position >= count - 2 && position < count && answered.Any(a => Related(a.Snapshot, q.Question)) ? 0 : 1)
            .ThenBy(q => plan.Coverage(q.Category))
            .ThenBy(q => position <= 4 ? plan.GroupCoverage(q.Category) : 0)
            .ThenByDescending(q => focus.Contains(q.Question.Definition.Category))
            .ThenBy(q => recentUse?.GetValueOrDefault(q.Question.Code) ?? 0)
            .ThenBy(q => RandomKey(seed, position, q.Question.Code))
            .ThenBy(q => q.Question.Code, StringComparer.Ordinal);

        foreach (var candidate in candidates)
        {
            if (!plan.CanChoose(candidate)) continue;
            var next = candidate.Question;
            if (next.Definition.Type is QuestionType.YesNo or QuestionType.Likert or QuestionType.Reflection)
                return next;
            return next with { Definition = next.Definition with
            {
                Options = next.Definition.Options.OrderBy(o => o.Exclusive)
                    .ThenBy(o => RandomKey(seed, position, next.Code + "/" + o.Id))
                    .ThenBy(o => o.Id, StringComparer.Ordinal).ToArray()
            } };
        }
        throw Unavailable();
    }

    public static bool Related(QuestionSnapshot a, QuestionSnapshot b) =>
        (a.Definition.RelatedIds?.Contains(b.Code, StringComparer.Ordinal) ?? false) &&
        (b.Definition.RelatedIds?.Contains(a.Code, StringComparer.Ordinal) ?? false) &&
        (a.Definition.Themes ?? []).Intersect(b.Definition.Themes ?? [], StringComparer.Ordinal).Any();

    private static IEnumerable<string> SelectedTags(ChallengeQuestion question)
    {
        var ids = question.Snapshot.Definition.Type == QuestionType.PriorityRanking ? question.Selected.Take(1) : question.Selected;
        return question.Snapshot.Definition.Options.Where(option => !option.Exclusive && ids.Contains(option.Id))
            .Select(option => option.Tag).OfType<string>().Distinct(StringComparer.Ordinal);
    }

    private static ulong RandomKey(byte[] seed, int position, string value) =>
        BinaryPrimitives.ReadUInt64BigEndian(HMACSHA256.HashData(seed, Encoding.UTF8.GetBytes($"{position}/{value}")));

    private static QuestionConfigurationException Unavailable() =>
        new("The enabled V2 questions cannot satisfy this challenge. Enable a balanced mix of formats, topics, neutral context and reflection items before starting.");

    private sealed record Candidate(QuestionSnapshot Question, int Category)
    {
        public int Type => (int)Question.Definition.Type;
        public bool Neutral => Question.Definition.NeutralContext;
    }

    // Solve category/format buckets and reserve a feasible continuation before selecting an individual question.
    // Future context slots reserve a neutral item so a later skip or timeout cannot invalidate a plan.
    private sealed class Feasibility
    {
        private readonly int count;
        private readonly bool standard;
        private readonly int[] categories = new int[Categories.Length];
        private readonly int[] quota = new int[TypeCount];
        private readonly int[,] inventory = new int[Categories.Length, TypeCount];
        private int filled;
        private int budget = 30_000;

        public Feasibility(int count, IReadOnlyList<ChallengeQuestion> history)
        {
            this.count = count;
            standard = count == 15;
            if (standard)
                foreach (var (type, amount) in StandardFormats) quota[(int)type] = amount;
            foreach (var item in history)
                Add(Array.IndexOf(Categories, item.Snapshot.Definition.Category), (int)item.Snapshot.Definition.Type);
        }

        public void Load(Candidate[] bank)
        {
            foreach (var candidate in bank)
                if (candidate.Category != Context || candidate.Neutral)
                    inventory[candidate.Category, candidate.Type]++;
        }

        public int Coverage(int category) => categories[category];
        public int GroupCoverage(int category) => category < General.Length
            ? categories.Take(General.Length).Sum()
            : categories.Skip(General.Length).Take(Relationship.Length).Sum();

        public bool Allowed(int category, int type)
        {
            var position = filled + 1;
            if (categories[category] >= 2 || standard && quota[type] <= 0) return false;
            if (position == count) return category == Reflection && type == (int)QuestionType.Reflection;
            if (category == Reflection || type == (int)QuestionType.Reflection) return false;
            if (category == Context)
                return position >= count - 2 && categories[Context] == 0;
            if (position == count - 1 && categories[Context] == 0) return false;
            return !standard || position > 4 || categories[category] == 0 && GroupCoverage(category) < 2;
        }

        public bool CanChoose(Candidate q)
        {
            var tracked = q.Category != Context || q.Neutral;
            if (tracked) inventory[q.Category, q.Type]--;
            Add(q.Category, q.Type);
            var feasible = Complete();
            Remove(q.Category, q.Type);
            if (tracked) inventory[q.Category, q.Type]++;
            return feasible;
        }

        private bool Complete()
        {
            if (--budget < 0) throw Unavailable();
            var left = count - filled;
            var general = Distinct(0, General.Length);
            var relationship = Distinct(General.Length, Context);
            var distinct = general + relationship + (categories[Context] > 0 ? 1 : 0) + (categories[Reflection] > 0 ? 1 : 0);
            var reserved = (categories[Context] == 0 ? 1 : 0) + (categories[Reflection] == 0 ? 1 : 0);
            if (standard && (distinct + left < 10 || Math.Max(0, 4 - general) + Math.Max(0, 4 - relationship) > left - reserved))
                return false;
            if (left == 0) return categories[Context] == 1 && categories[Reflection] == 1;
            if (standard && !FormatCapacity()) return false;

            var formatOrder = Enumerable.Range(0, TypeCount).OrderByDescending(type => quota[type]).ToArray();
            // Gain coverage first and leave at least one neutral context format available.
            for (var used = 0; used < 2; used++)
            {
                var first = (filled == count - 1 ? Reflection : filled == count - 2 && categories[Context] == 0 ? Context : 0);
                var last = first == 0 ? Context : first;
                for (var category = first; category <= last; category++)
                {
                    if (categories[category] != used) continue;
                    foreach (var type in formatOrder)
                    {
                        if (inventory[category, type] <= 0 || !Allowed(category, type)) continue;
                        inventory[category, type]--;
                        Add(category, type);
                        var success = Complete();
                        Remove(category, type);
                        inventory[category, type]++;
                        if (success) return true;
                    }
                }
            }
            return false;
        }

        private int Distinct(int first, int last)
        {
            var result = 0;
            for (var category = first; category < last; category++)
                if (categories[category] > 0) result++;
            return result;
        }

        private bool FormatCapacity()
        {
            if (categories[Context] == 0 && !Enumerable.Range(0, TypeCount).Any(t => quota[t] > 0 && inventory[Context, t] > 0))
                return false;
            for (var type = 0; type < TypeCount; type++)
            {
                if (quota[type] <= 0) continue;
                var capacity = 0;
                for (var category = 0; category < Categories.Length; category++)
                    capacity += Math.Min(inventory[category, type], (category >= Context ? 1 : 2) - categories[category]);
                if (capacity < quota[type]) return false;
            }
            return true;
        }

        private void Add(int category, int type) { categories[category]++; quota[type]--; filled++; }
        private void Remove(int category, int type) { categories[category]--; quota[type]++; filled--; }
    }
}
