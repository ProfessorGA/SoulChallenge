using System.Security.Cryptography;
using System.Text;
using SoulChallenge.Domain;

namespace SoulChallenge.Application;

public interface IQuestionSelectionService
{
    QuestionSnapshot Select(Guid challengeId, int count, bool adaptive, Category[] focus, IReadOnlyList<QuestionSnapshot> bank, IReadOnlyList<ChallengeQuestion> history);
}

public sealed class QuestionSelectionService : IQuestionSelectionService
{
    public QuestionSnapshot Select(Guid challengeId, int count, bool adaptive, Category[] focus, IReadOnlyList<QuestionSnapshot> bank, IReadOnlyList<ChallengeQuestion> history)
    {
        var position = history.Count + 1;
        var used = history.Select(x => x.Snapshot.Code).ToHashSet();
        var coverage = history.GroupBy(x => x.Snapshot.Definition.Category).ToDictionary(x => x.Key, x => x.Count());
        var groups = history.Where(x => x.Status == ResponseStatus.Answered)
            .Select(x => x.Snapshot.Definition.Group).OfType<string>().ToHashSet();
        var previous = history.LastOrDefault(x => x.Status == ResponseStatus.Answered);
        var branches = previous?.Snapshot.Definition.Options
            .Where(x => previous.Selected.Contains(x.Id)).Select(x => x.Branch).OfType<Category>().ToHashSet() ?? [];
        var related = previous?.Snapshot.Definition.RelatedIds ?? [];
        var ranked = bank.Where(q => !used.Contains(q.Code))
            .OrderByDescending(q => StageFit(q.Definition, position, count, groups))
            .ThenBy(q => coverage.GetValueOrDefault(q.Definition.Category))
            .ThenByDescending(q => adaptive && position > 4 && (branches.Contains(q.Definition.Category) || related.Contains(q.Code)))
            .ThenByDescending(q => focus.Contains(q.Definition.Category))
            .ThenBy(q => Key(challengeId, position, q.Code), StringComparer.Ordinal);
        var next = ranked.FirstOrDefault() ?? throw new InvalidOperationException("Question bank has too few active questions.");
        if (next.Definition.Type is QuestionType.Likert or QuestionType.YesNo)
            return next;
        return next with { Definition = next.Definition with
        {
            Options = next.Definition.Options.OrderBy(o => Key(challengeId, position, next.Code + ":" + o.Id), StringComparer.Ordinal).ToArray()
        } };
    }

    private static int StageFit(QuestionDefinition question, int position, int count, HashSet<string> groups)
    {
        if (position == count && question.FinalReflection) return 5;
        if (question.FinalReflection) return -1;
        if (position == count - 1 && question.Group is { } group && groups.Contains(group)) return 4;
        if (position <= 4 && question.Difficulty == Difficulty.Introductory) return 3;
        if (position >= count - 4 && position < count && question.Difficulty == Difficulty.Complex) return 3;
        return question.Difficulty == Difficulty.Intermediate ? 2 : 1;
    }

    private static string Key(Guid challenge, int position, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{challenge:N}/{position}/{code}")));
}

public static class QuestionRules
{
    public static readonly string[] EvidenceTags = ["OPEN", "PRIV", "IMPACT", "TIMING", "CONTEXT", "DUTY", "FAIR", "CARE", "DIALOG",
        "BOUND", "AUTON", "REPAIR", "EVID", "REFLECT", "SPACE", "LOYAL", "COMP", "SELF", "SAFETY", "GROWTH", "UNCERTAIN", "YES", "NO", "DEPENDS"];

    public static bool Valid(QuestionDefinition? q, string bankVersion = BankVersions.V1)
    {
        if (q is null || string.IsNullOrWhiteSpace(q.Text) || q.Text.Length > 900 || q.Options is null ||
            q.Options.Length is < 2 or > 8 || q.Group?.Length > 80 || q.RelatedIds?.Length > (bankVersion == BankVersions.V1 ? 16 : 150) ||
            !Enum.IsDefined(q.Category) || !Enum.IsDefined(q.Difficulty) || !Enum.IsDefined(q.Type))
            return false;
        if (q.Options.Any(x => x is null || string.IsNullOrWhiteSpace(x.Id) || x.Id.Length > 24 ||
            string.IsNullOrWhiteSpace(x.Text) || x.Text.Length > 280 || string.IsNullOrWhiteSpace(x.Theme) ||
            x.Theme.Length > 80 || x.Index is < 0 or > 100 || x.Branch is { } branch && !Enum.IsDefined(branch)))
            return false;
        if (q.Options.Select(x => x.Id).Distinct().Count() != q.Options.Length) return false;
        if (bankVersion == BankVersions.V2) return ValidV2(q);
        if (bankVersion == BankVersions.V3) return ValidV3(q);
        return q.Type switch
        {
            QuestionType.YesNo => q.Options.Length == 2,
            QuestionType.Likert => q.Options.Length == 5,
            QuestionType.MultipleSelection => q.MaxSelections >= 2 && q.MaxSelections <= q.Options.Length,
            _ => true
        };
    }

    public static bool HasMalayalam(string? text, int length) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= length && text.Any(c => c is >= '\u0d00' and <= '\u0d7f');

    private static bool ValidV3(QuestionDefinition q)
    {
        if (q.V3 is not { } m || !Enum.IsDefined(m.Primary) || !Enum.IsDefined(m.Phase) ||
            m.Secondary is null || m.Secondary.Any(d => !Enum.IsDefined(d) || d == m.Primary) ||
            m.Secondary.Distinct().Count() != m.Secondary.Length ||
            string.IsNullOrWhiteSpace(m.Context) || m.Context.Length > 64 ||
            string.IsNullOrWhiteSpace(m.Principle) || m.Principle.Length > 64 ||
            m.TranslationStatus is not ("Draft" or "Reviewed") ||
            m.Limitation is null || string.IsNullOrWhiteSpace(m.Limitation.En) || !HasMalayalam(m.Limitation.Ml, 900) ||
            !HasMalayalam(m.Malayalam, 900) || m.DefaultTimeSeconds != QuestionTimingService.StandardSeconds(q.Difficulty) ||
            m.MinimumTimeSeconds != m.DefaultTimeSeconds || m.MaximumTimeSeconds is > 180 || m.MaximumTimeSeconds < m.DefaultTimeSeconds ||
            q.Options.Any(o => !HasMalayalam(o.Malayalam, 360) || o.Index.HasValue || o.Branch.HasValue ||
                (o.Exclusive ? o.Tag is not null : !EvidenceTags.Contains(o.Tag))) ||
            q.Options.Select(o => o.Text.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != q.Options.Length ||
            q.Options.Select(o => o.Malayalam!.Trim()).Distinct(StringComparer.Ordinal).Count() != q.Options.Length ||
            q.Type == QuestionType.Likert || q.FinalReflection != (q.Type == QuestionType.Reflection) ||
            q.FinalReflection != (m.Phase == QuestionPhase.Reflection)) return false;
        if (q.Type == QuestionType.MultipleSelection)
            return q.Options.Count(o => o.Exclusive) == 1 && q.MaxSelections is >= 2 and <= 3 && q.MaxSelections < q.Options.Length;
        if (q.Options.Any(o => o.Exclusive)) return false;
        return q.Type switch
        {
            QuestionType.YesNo => q.Options.Select(o => o.Tag).SequenceEqual(["YES", "NO", "DEPENDS"]),
            QuestionType.PriorityRanking => q.Options.Length is >= 3 and <= 4,
            _ => q.Options.Length is >= 3 and <= 5
        };
    }

    private static bool ValidV2(QuestionDefinition q)
    {
        if (!AdaptiveQuestionEngine.Categories.Contains(q.Category) || q.Type == QuestionType.Likert ||
            q.FinalReflection != (q.Type == QuestionType.Reflection) || q.FinalReflection != (q.Category == Category.FinalSelfReflection) ||
            q.NeutralContext && q.Category != Category.ContextAndConsistency ||
            q.Themes?.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 80) == true ||
            q.Options.Any(x => x.Index.HasValue || x.Branch.HasValue || (x.Exclusive ? x.Tag is not null : !EvidenceTags.Contains(x.Tag))))
            return false;
        if (q.Type == QuestionType.MultipleSelection)
            return q.Options.Count(x => x.Exclusive) == 1 && q.MaxSelections is >= 2 and <= 3 && q.MaxSelections < q.Options.Length;
        if (q.Options.Any(x => x.Exclusive)) return false;
        return q.Type != QuestionType.YesNo || q.Options.Select(x => x.Tag).SequenceEqual(["YES", "NO", "DEPENDS"]);
    }

    public static bool ValidAnswer(QuestionDefinition q, string[]? selected)
    {
        if (selected is null || selected.Length != selected.Distinct().Count() ||
            selected.Any(id => q.Options.All(o => o.Id != id))) return false;
        return q.Type switch
        {
            QuestionType.PriorityRanking => selected.Length == q.Options.Length,
            QuestionType.MultipleSelection => selected.Length >= 1 && selected.Length <= q.MaxSelections &&
                (selected.Length == 1 || q.Options.All(o => !o.Exclusive || !selected.Contains(o.Id))),
            _ => selected.Length == 1
        };
    }
}
