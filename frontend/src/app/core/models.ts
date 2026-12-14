export const legacyCategories = ['Honesty', 'Integrity', 'Empathy', 'Accountability', 'Fairness', 'RelationshipTrust',
  'Commitment', 'Boundaries', 'EmotionalResponsibility', 'SelfAwareness', 'ConflictResolution', 'DecisionMaking', 'ResponseConsistency'] as const;
export const v2Categories = ['HonestyAndCredit', 'LoyaltyAndCommitment', 'SelfControlAndCompetingIncentives', 'RelationshipBoundaries',
  'PrivacyAndTransparency', 'Accountability', 'Empathy', 'SelfInterestAndFairness', 'EmotionalMaturity', 'TrustAndReliability',
  'JealousyAndPersonalFreedom', 'ForgivenessAndRepair', 'SocialInfluenceAndIndependence', 'ContextAndConsistency', 'FinalSelfReflection'] as const;
export const categories = [...new Set([...legacyCategories, ...v2Categories])] as const;
export const questionTypes = ['SingleChoice', 'YesNo', 'MultipleSelection', 'SituationalJudgement', 'Likert', 'PriorityRanking', 'Reflection'] as const;
export const evidenceTags = ['OPEN', 'PRIV', 'IMPACT', 'TIMING', 'CONTEXT', 'DUTY', 'FAIR', 'CARE', 'DIALOG', 'BOUND', 'AUTON', 'REPAIR',
  'EVID', 'REFLECT', 'SPACE', 'LOYAL', 'COMP', 'SELF', 'SAFETY', 'GROWTH', 'UNCERTAIN', 'YES', 'NO', 'DEPENDS'] as const;
export type BankVersion = '1.0.0' | '2.0.0' | '3.0.0';
export type Language = 'en' | 'ml';
export type TimingMode = 'Standard' | 'Extended' | 'Untimed';
export interface BilingualText { en: string; ml: string }
export interface SummaryFinding { kind: string; text: BilingualText; references: string[] }
export interface SoulSummary {
  title: BilingualText; executive: BilingualText; conclusion: BilingualText; limitation: BilingualText;
  coverage: { dimension: string; presented: number; answered: number }[];
  priorities: { priority: string; label: BilingualText; items: number; contexts: number; references: string[] }[];
  dimensions: SummaryFinding[]; strengths: SummaryFinding[]; comparisons: SummaryFinding[];
  clarifications: SummaryFinding[]; reflections: SummaryFinding[]; translationVersion: number;
}
export const difficulties = ['Introductory', 'Intermediate', 'Complex'] as const;
export const stages = ['WaitingForParticipant', 'Joined', 'ConsentAccepted', 'InProgress', 'Submitted', 'Analysing', 'AnalysisCompleted',
  'Completed', 'Withdrawn', 'Cancelled', 'Expired', 'Archived'] as const;

export type Category = typeof categories[number];
export type QuestionType = typeof questionTypes[number];
export type Stage = typeof stages[number];
export type Difficulty = typeof difficulties[number];
export type ReportStatus = 'Pending' | 'Generated' | 'AwaitingReview' | 'Reviewed' | 'ApprovedForReveal';
export type ResponseStatus = 'Presented' | 'Answered' | 'Skipped' | 'TimedOut';
export const completeStages: readonly Stage[] = ['Submitted', 'Analysing', 'AnalysisCompleted', 'Completed'];
export const terminalStages: readonly Stage[] = ['Withdrawn', 'Cancelled', 'Expired', 'Archived'];
export const label = (name: string | null | undefined) => name?.replace(/([a-z])([A-Z])/g, '$1 $2') ?? '—';

export interface Page<T> { items: T[]; total: number; page: number; size: number }
export interface Tokens { accessToken: string; refreshToken: string; expiresAt: string; username: string }
export interface Consent { version: string; adult: boolean; participate: boolean; shareSubmitted: boolean; live: boolean; ai: boolean; at: string }
export interface Question {
  id: string; position: number; text: string; type: QuestionType; maxSelections: number; presentedAt: string; deadline: string;
  options: { id: string; text: string; exclusive?: boolean; malayalam?: string }[]; bankVersion?: BankVersion;
  malayalam?: string; difficulty?: Difficulty; timed?: boolean; timeSeconds?: number;
}
export interface Progress { answered: number; skipped: number; timedOut: number; presented: number }
export interface Session {
  id: string; participantName: string; title?: string; status: Stage; revision: number; questionCount: number; questionSeconds: number;
  serverTime: string; consent?: Consent; question?: Question; progress: Progress; revealExpiresAt?: string; deletionRequested: boolean;
  bankVersion?: BankVersion; quickReflection?: { highlights: Observation[] } | null;
  language?: Language; timingMode?: TimingMode; reportStatus?: ReportStatus;
}
export interface Challenge {
  id: string; participantName: string; title?: string; status: Stage; createdAt: string; lastActivity: string; startedAt?: string; submittedAt?: string;
  invitationExpiresAt: string; lastSeen?: string; online: boolean; questionCount: number; questionSeconds: number; revealSeconds: number;
  position: number; consented: boolean; reportStatus?: ReportStatus; deletionRequested: boolean;
  bankVersion?: BankVersion;
}
export interface Answer {
  id: string; position: number; code: string; version: number; category: Category; text: string;
  presentedAt: string; deadline: string; status: ResponseStatus; answer: string[];
  malayalam?: string; malayalamAnswer?: string[];
}
export interface AiStatus { status: string; enabled: boolean; provider?: string; providers: string[]; used: number; maximum: number; allowed: boolean }
export interface Reveal { active: boolean; expiresAt?: string; startsAt?: string; revokedAt?: string; serverTime: string }
export interface ChallengeDetail {
  challenge: Challenge; consent?: Consent; progress: Progress; serverTime: string; elapsedSeconds: number;
  currentDeadline?: string; answers: Answer[]; reveal: Reveal; adaptive: boolean; templateId: string;
  language?: Language; timingMode?: TimingMode; preliminary?: SoulSummary; currentQuestion?: Question; ai?: AiStatus; preliminaryAi?: AiCommentary;
}
export interface Invitation { id: string; invitationUrl: string; invitationExpiresAt: string; status: Stage; bankVersion?: BankVersion }
export interface Dashboard {
  total: number; waiting: number; online: number; active: number; submitted: number; awaitingReview: number; completed: number; expired: number;
  averageSeconds?: number; completionRate: number; distribution: {status: string; count: number}[];
  coverage: {status: string; count: number}[]; daily: {date: string; count: number}[];
  banks?: {bankVersion: BankVersion; count: number}[];
}
export interface Dimension { category: Category; presented: number; answered: number; index: number | null }
export interface Observation { interpretation: string; evidenceReferences: string[]; limitation: string; reflectionTopic?: string }
export interface FormatCoverage { type: QuestionType; presented: number; answered: number }
export interface ResponseEvidence { reference: string; category: Category; type: QuestionType; prompt: string; optionIds: string[]; options: string[]; priorities: string[]; context: string; primary?: string; secondary?: string[]; malayalamPrompt?: string; malayalamOptions?: string[] }
export interface Findings { dimensions: Dimension[]; observations: Observation[]; comparisons: Observation[]; limitation: string; bankVersion?: BankVersion; positions?: number; formats?: FormatCoverage[] }
export interface Results extends Findings { serverTime: string; expiresAt: string; soulSummary?: SoulSummary; commentary?: BilingualText; progress?: Pick<Progress, 'answered'|'skipped'|'timedOut'> }
export interface ReportContent extends Findings { answered: number; skipped: number; timedOut: number; version: string; evidence?: ResponseEvidence[]; soulSummary?: SoulSummary }
export interface AiCommentary {
  executiveSummary: string; expressedValues: string[]; contextualObservations: string[]; reflectionTopics: string[];
  followUpQuestions: string[]; evidenceReferences: string[]; limitations: string[];
}
export interface Revision { id: string; at: string; status: ReportStatus; note?: string; commentary?: BilingualText; sourceRevisionId?: string }
export interface ReportRow { id: string; challengeId: string; generatedAt: string; status: ReportStatus; participantName: string; title?: string }
export interface ReportView {
  challenge: Challenge; report: ReportRow & { content: ReportContent; ai?: AiCommentary; aiModel?: string; draftRevisionId?: string; approvedRevisionId?: string };
  questions: Answer[]; revisions: Revision[]; reveal: Reveal; deletionRequested: boolean;
}
export interface Template { id: string; name: string; description: string; focus: Category[]; active: boolean }
export interface Settings { defaultQuestionCount: number; defaultQuestionSeconds: number; defaultRevealDurationSeconds: number; minimumIndexResponses: number }
export interface BankOption { id: string; text: string; theme: string; index: number | null; branch: Category | null; tag?: string | null; exclusive?: boolean; malayalam?: string }
export interface Definition {
  text: string; category: Category; type: QuestionType; difficulty: Difficulty; options: BankOption[];
  group: string | null; relatedIds: string[]; maxSelections: number; finalReflection: boolean; themes?: string[]; neutralContext?: boolean;
  v3?: { malayalam: string; primary: string; secondary: string[]; phase: string; context: string; principle: string; translationStatus: 'Draft'|'Reviewed'; defaultTimeSeconds: number; minimumTimeSeconds: number; maximumTimeSeconds: number };
}
export interface BankQuestion { code: string; active: boolean; version: number; definition: Definition; versions?: number[]; bankVersion?: BankVersion; currentVersion?: number }
export interface SelectionPreview { bankVersion: BankVersion; positions: { position: number; code: string; version: number; type: QuestionType; category: Category; text: string; phase?: string; malayalam?: string }[] }
export interface AuditEntry { id: string; challengeId?: string; at: string; action: string }
