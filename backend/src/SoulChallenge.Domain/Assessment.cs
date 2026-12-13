namespace SoulChallenge.Domain;

public enum Stage { Draft, Created, WaitingForParticipant, Joined, ConsentAccepted, InProgress, Submitted, Analysing, AnalysisCompleted, Completed, Withdrawn, Cancelled, Expired, Archived }
public enum Category { Honesty, Integrity, Empathy, Accountability, Fairness, RelationshipTrust, Commitment, Boundaries, EmotionalResponsibility, SelfAwareness, ConflictResolution, DecisionMaking, ResponseConsistency }
public enum QuestionType { SingleChoice, YesNo, MultipleSelection, SituationalJudgement, Likert, PriorityRanking }
public enum Difficulty { Introductory, Intermediate, Complex }
public enum ResponseStatus { Presented, Answered, Skipped, TimedOut }
public enum ReportStatus { Pending, Generated, AwaitingReview, Reviewed, ApprovedForReveal }
public enum JobStatus { Pending, Running, Completed }

public sealed record Option(string Id, string Text, string Theme, int? Index = null, Category? Branch = null);
public sealed record QuestionDefinition(string Text, Category Category, QuestionType Type, Difficulty Difficulty,
    Option[] Options, string? Group = null, string[]? RelatedIds = null, int MaxSelections = 2, bool FinalReflection = false);
public sealed record QuestionSnapshot(string Code, int Version, QuestionDefinition Definition);
public sealed record Dimension(Category Category, int Presented, int Answered, int? Index);
public sealed record Observation(string Interpretation, string[] EvidenceReferences, string Limitation, string? ReflectionTopic);
public sealed record AiCommentary(string ExecutiveSummary, string[] ExpressedValues, string[] ContextualObservations,
    string[] ReflectionTopics, string[] FollowUpQuestions, string[] EvidenceReferences, string[] Limitations);
public sealed record ReportContent(int Answered, int Skipped, int TimedOut, Dimension[] Dimensions,
    Observation[] Observations, Observation[] Comparisons, string Limitation, string Version);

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
    public bool Active { get; set; } = true;
    public int CurrentVersion { get; set; } = 1;
    public List<QuestionVersion> Versions { get; set; } = [];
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
}

public sealed class ReportRevision
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChallengeId { get; set; }
    public DateTimeOffset At { get; set; }
    public ReportStatus Status { get; set; }
    public string? Note { get; set; }
}

public sealed class ResultRevealSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ChallengeId { get; set; }
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public bool ExpirationPublished { get; set; }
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
}

public sealed class AiRequestUsage
{
    public DateOnly Day { get; set; }
    public int Count { get; set; }
}
