namespace SoulChallenge.Domain;

public enum Stage { Draft, Created, WaitingForParticipant, Joined, ConsentAccepted, InProgress, Submitted, Analysing, AnalysisCompleted, Completed, Withdrawn, Cancelled, Expired, Archived }
public enum Category { Honesty, Integrity, Empathy, Accountability, Fairness, RelationshipTrust, Commitment, Boundaries, EmotionalResponsibility, SelfAwareness, ConflictResolution, DecisionMaking, ResponseConsistency,
    HonestyAndCredit, LoyaltyAndCommitment, SelfControlAndCompetingIncentives, RelationshipBoundaries, PrivacyAndTransparency, SelfInterestAndFairness, EmotionalMaturity, TrustAndReliability, JealousyAndPersonalFreedom, ForgivenessAndRepair, SocialInfluenceAndIndependence, ContextAndConsistency, FinalSelfReflection }
public enum QuestionType { SingleChoice, YesNo, MultipleSelection, SituationalJudgement, Likert, PriorityRanking, Reflection }
public enum Difficulty { Introductory, Intermediate, Complex }
public enum ResponseStatus { Presented, Answered, Skipped, TimedOut }
public enum ReportStatus { Pending, Generated, AwaitingReview, Reviewed, ApprovedForReveal }
public enum JobStatus { Pending, Running, Completed }
public enum AssessmentDimension { HonestyIntegrity, LoyaltyCommitment, TrustTransparency, SelfControlDecisions, EmotionalMaturity, EmpathyRespect, Accountability, RelationshipValues }
public enum QuestionPhase { Core, Adaptive, Comparison, Clarification, Reflection }
public enum TimingMode { Standard, Extended, Untimed }

public static class BankVersions
{
    public const string V1 = "1.0.0";
    public const string V2 = "2.0.0";
    public const string V3 = "3.0.0";
}

public sealed record Option(string Id, string Text, string Theme, int? Index = null, Category? Branch = null,
    string? Tag = null, bool Exclusive = false, string? Malayalam = null);
public sealed record BilingualText(string En, string Ml);
public sealed record V3Question(string Malayalam, AssessmentDimension Primary, AssessmentDimension[] Secondary,
    QuestionPhase Phase, string Context, string Principle, int DefaultTimeSeconds, int MinimumTimeSeconds, int MaximumTimeSeconds,
    string TranslationStatus, BilingualText Limitation, string? InheritedFrom = null);
public sealed record QuestionDefinition(string Text, Category Category, QuestionType Type, Difficulty Difficulty,
    Option[] Options, string? Group = null, string[]? RelatedIds = null, int MaxSelections = 2, bool FinalReflection = false,
    string[]? Themes = null, bool NeutralContext = false, V3Question? V3 = null);
public sealed record QuestionSnapshot(string Code, int Version, QuestionDefinition Definition, string BankVersion = BankVersions.V1);
public sealed record PinnedQuestion(string Code, int Version);
public sealed record PinnedBank(PinnedQuestion[] Questions, Category[] Focus);
public sealed record Dimension(Category Category, int Presented, int Answered, int? Index);
public sealed record FormatCoverage(QuestionType Type, int Presented, int Answered);
public sealed record ResponseEvidence(string Reference, Category Category, QuestionType Type, string Prompt,
    string[] OptionIds, string[] Options, string[] Priorities, string Context,
    AssessmentDimension? Primary = null, AssessmentDimension[]? Secondary = null, string[]? Related = null,
    string? MalayalamPrompt = null, string[]? MalayalamOptions = null, BilingualText? Limitation = null);
public sealed record Observation(string Interpretation, string[] EvidenceReferences, string Limitation, string? ReflectionTopic);
public sealed record AiCommentary(string ExecutiveSummary, string[] ExpressedValues, string[] ContextualObservations,
    string[] ReflectionTopics, string[] FollowUpQuestions, string[] EvidenceReferences, string[] Limitations);
public sealed record AssessmentCoverage(AssessmentDimension Dimension, int Presented, int Answered);
public sealed record SummaryFinding(string Kind, BilingualText Text, string[] References);
public sealed record ValuePattern(string Priority, BilingualText Label, int Items, int Contexts, string[] References);
public sealed record SoulSummary(BilingualText Title, BilingualText Executive, BilingualText Conclusion, BilingualText Limitation,
    AssessmentCoverage[] Coverage, ValuePattern[] Priorities, SummaryFinding[] Dimensions, SummaryFinding[] Strengths,
    SummaryFinding[] Comparisons, SummaryFinding[] Clarifications, SummaryFinding[] Reflections, int TranslationVersion = 1);
public sealed record ReportContent(int Answered, int Skipped, int TimedOut, Dimension[] Dimensions,
    Observation[] Observations, Observation[] Comparisons, string Limitation, string Version,
    string BankVersion = BankVersions.V1, int Positions = 0, FormatCoverage[]? Formats = null, ResponseEvidence[]? Evidence = null,
    SoulSummary? SoulSummary = null);

public sealed class Challenge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ParticipantName { get; set; } = "";
    public string? Title { get; set; }
    public Stage Status { get; set; } = Stage.WaitingForParticipant;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastActivity { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public string? InvitationHash { get; set; }
    public DateTimeOffset InvitationExpiresAt { get; set; }
    public int QuestionCount { get; set; } = 15;
    public int QuestionSeconds { get; set; } = 30;
    public int RevealSeconds { get; set; } = 60;
    public bool Adaptive { get; set; } = true;
    public Guid TemplateId { get; set; }
    public long Revision { get; set; }
    public string BankVersion { get; set; } = BankVersions.V1;
    public byte[]? SelectionSeed { get; set; }
    public PinnedBank? SelectionPool { get; set; }
    public string Language { get; set; } = "en";
    public TimingMode TimingMode { get; set; }
    public SoulSummary? PreliminarySummary { get; set; }
    public AiCommentary? PreliminaryAi { get; set; }
    public DateTimeOffset? LiveAiDueAt { get; set; }
    public DateTimeOffset? LiveAiClaimedAt { get; set; }
}

public sealed class ChallengeSession
{
    public Guid ChallengeId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    public DateTimeOffset? OnlineUntil { get; set; }
}

public sealed class ConsentRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChallengeId { get; set; }
    public DateTimeOffset At { get; set; }
    public string Version { get; set; } = "1.0";
    public bool Adult { get; set; }
    public bool Participate { get; set; }
    public bool ShareSubmitted { get; set; }
    public bool Live { get; set; }
    public bool Ai { get; set; }
}

public sealed class QuestionnaireTemplate
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;
    public Category[] Focus { get; set; } = [];
}

public sealed class Question
{
    public string Code { get; set; } = "";
    public string BankVersion { get; set; } = BankVersions.V1;
    public bool Active { get; set; } = true;
    public int CurrentVersion { get; set; } = 1;
    public List<QuestionVersion> Versions { get; set; } = [];
}

public sealed class QuestionSelectionHistory
{
    public Guid ChallengeId { get; set; }
    public string BankVersion { get; set; } = BankVersions.V2;
    public string SequenceFingerprint { get; set; } = "";
    public string SetFingerprint { get; set; } = "";
    public string ReservationKey { get; set; } = "";
    public string[] QuestionCodes { get; set; } = [];
    public DateTimeOffset ReservedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public bool ReusedSet { get; set; }
}

public sealed class QuestionVersion
{
    public string QuestionCode { get; set; } = "";
    public int Version { get; set; }
    public QuestionDefinition Definition { get; set; } = null!;
}

public sealed class ChallengeQuestion
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChallengeId { get; set; }
    public int Position { get; set; }
    public QuestionSnapshot Snapshot { get; set; } = null!;
    public DateTimeOffset PresentedAt { get; set; }
    public DateTimeOffset Deadline { get; set; }
    public bool TranslationAllowanceUsed { get; set; }
    public DateTimeOffset? AnsweredAt { get; set; }
    public ResponseStatus Status { get; set; }
    public string[] Selected { get; set; } = [];
}

public sealed class AnalysisJob
{
    public Guid ChallengeId { get; set; }
    public JobStatus Status { get; set; }
    public DateTimeOffset AvailableAt { get; set; }
    public Guid Lease { get; set; }
    public int Attempts { get; set; }
}

public sealed class AnalysisReport
{
    public Guid ChallengeId { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset GeneratedAt { get; set; }
    public ReportStatus Status { get; set; }
    public ReportContent Content { get; set; } = null!;
    public AiCommentary? Ai { get; set; }
    public string? AiModel { get; set; }
    public Guid? DraftRevisionId { get; set; }
    public Guid? ApprovedRevisionId { get; set; }
}

public sealed class ReportRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChallengeId { get; set; }
    public DateTimeOffset At { get; set; }
    public ReportStatus Status { get; set; }
    public string? Note { get; set; }
    public BilingualText? Commentary { get; set; }
    public Guid? SourceRevisionId { get; set; }
}

public sealed class ResultRevealSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChallengeId { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public bool ExpirationPublished { get; set; }
    public Guid? ApprovedRevisionId { get; set; }
    public bool IsActive(DateTimeOffset now) => RevokedAt is null && now >= StartsAt && now < ExpiresAt;
}

public sealed class DeletionRequest
{
    public Guid ChallengeId { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
}

public sealed class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ChallengeId { get; set; }
    public DateTimeOffset At { get; set; }
    public string Action { get; set; } = "";
}

public sealed class ApplicationSetting
{
    public int Id { get; set; } = 1;
    public int DefaultQuestionCount { get; set; } = 15;
    public int DefaultQuestionSeconds { get; set; } = 30;
    public int DefaultRevealDurationSeconds { get; set; } = 60;
    public int MinimumIndexResponses { get; set; } = 2;
    public bool? AiEnabled { get; set; }
    public string? AiProvider { get; set; }
}

public sealed class AiRequestUsage
{
    public DateOnly Day { get; set; }
    public int Count { get; set; }
}
