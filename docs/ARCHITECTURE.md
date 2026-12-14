# Architecture

V3 keeps the existing browser, API, database and worker boundaries. Each challenge pins its active question revisions. PostgreSQL stores the deadline, selected option IDs, language and reading allowance. Angular translates the current snapshot without reloading or asking a translation service.

The API computes preliminary V3 findings from confirmed answers. The workflow worker writes the final deterministic report and an immutable draft record before optional AI work. Reviewed results bind the reveal grant to the approved draft. See [V3 upgrade](V3_UPGRADE.md).

```mermaid
flowchart LR
  B[Angular browser app] -->|Bearer REST| A[ASP.NET Core API]
  B -->|SignalR WebSocket| H[Challenge hub]
  A --> P[(PostgreSQL)]
  H --> P
  W[Database-backed workflow worker] --> P
  A --> R[PDF renderer]
  W -->|Optional anonymous coverage| E[Configured AI provider]
```

Administrator routes and participant sessions use separate authentication schemes and DTOs. The browser uses Angular Signals for page state, Reactive Forms for data entry, and lazy routes for the participant and administration portals. Chart.js loads only inside chart views.

Domain types hold assessment data and states. The application library selects and validates questions and produces deterministic observations. Infrastructure provides PostgreSQL persistence and PDF rendering. The API owns HTTP, Identity, resource authorization, SignalR notices and hosted workflow processing.

A challenge transaction serializes modifications using a PostgreSQL row lock. Invitations, consent revisions, questions, answer snapshots, jobs and result grants survive a process restart. PostgreSQL authorizes time and state transitions. Browser countdowns start from the server timestamp and advance using a monotonic clock.

SignalR groups carry challenge identifiers and event metadata. A client refreshes its own authorized view for the content associated with an event. Reconnection and periodic REST polling recover missed events. Run one API instance with the current in-process SignalR group model.
