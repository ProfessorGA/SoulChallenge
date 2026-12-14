using SoulChallenge.Domain;

namespace SoulChallenge.Application;

public static class QuestionTimingService
{
    public const int LanguageAllowance = 10;

    public static int StandardSeconds(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Introductory => 30,
        Difficulty.Intermediate => 45,
        Difficulty.Complex => 60,
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty))
    };

    public static DateTimeOffset Deadline(Challenge challenge, QuestionDefinition definition, DateTimeOffset now) =>
        challenge.BankVersion != BankVersions.V3 ? now.AddSeconds(challenge.QuestionSeconds) :
        challenge.TimingMode == TimingMode.Untimed ? DateTimeOffset.MaxValue :
        now.AddSeconds(challenge.TimingMode == TimingMode.Extended
            ? Math.Min(definition.V3!.MaximumTimeSeconds, Math.Max(challenge.QuestionSeconds, 2 * definition.V3.DefaultTimeSeconds))
            : definition.V3!.DefaultTimeSeconds);

    public static void AccommodateLanguage(Challenge challenge, ChallengeQuestion? question, Guid? currentId, DateTimeOffset now)
    {
        if (challenge.BankVersion != BankVersions.V3 || challenge.TimingMode != TimingMode.Standard || question is null ||
            question.Id != currentId || question.Status != ResponseStatus.Presented || question.Deadline <= now ||
            question.TranslationAllowanceUsed) return;
        var cap = question.PresentedAt.AddSeconds(question.Snapshot.Definition.V3!.MaximumTimeSeconds);
        var allowed = question.Deadline.AddSeconds(LanguageAllowance);
        question.Deadline = allowed > cap ? cap : allowed;
        question.TranslationAllowanceUsed = true;
    }
}
