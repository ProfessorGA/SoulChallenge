# PostgreSQL schema

V3 adds language, timing mode, one-use translation allowance, preliminary analysis and revision-bound approval and reveal columns. Immutable questions keep bilingual text and interpretation metadata together in JSONB. The final report stores both deterministic narratives and response-specific evidence in its existing content aggregate. A bounded optional live AI preview has a claim timestamp and an indexed due time. Initial V1/V2 rows continue to use their existing formats and deadlines.

| Tables | Purpose and constraints |
|---|---|
| Identity tables and RefreshTokens | Identity users and roles. Refresh grants use a unique SHA-256 hash, session ID, expiry and revocation. |
| Challenges, Sessions, Consents, Deletions | Lifecycle, hashed invite, scoped participant grant, versioned consent and deletion queue. One participant session and one deletion request per challenge. |
| Templates, Questions, Versions | Configurable category focus, question code, active flag, immutable versions with authored JSONB options, scoring and branching metadata. |
| Presented | One question snapshot per challenge and position. Stores deadline, selected option IDs and the confirmed, skipped or timed-out disposition. |
| Jobs, Reports, ReportRevisions | One job and one report per submitted challenge. Derived dimensions, observations and optional AI payload live with the report as JSONB. Review changes are appended as revisions. |
| Reveals, Audit, Settings, AiUsage | Result grants, minimal audit, workspace defaults and aggregate daily outbound AI usage. |

The initial migration lives in the infrastructure project. Columns used for challenge status, creation, invitation and session hashes, question position and deadline, jobs, reports and reveal expiry are indexed. Foreign keys cascade through participant records when the challenge is deleted. Audit events lose the linked challenge ID and retain the action and timestamp.

Run `--initialize` with a migration connection to apply the EF migration, seed questions/templates and provision the initial administrator. Seeding keeps existing edits. Review migration SQL before applying future changes. PostgreSQL uses UTC instants, and production Npgsql configuration requires hostname-verified TLS.

See [deployment](DEPLOYMENT.md) for the Neon procedure and [database scripts](../database/scripts/README.md) for migration review and backups.
