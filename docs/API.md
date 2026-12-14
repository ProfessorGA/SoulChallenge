# HTTP API

For V3, `POST /participant/language` accepts `language` and the displayed `questionId`. The authenticated session returns a current English and Malayalam snapshot, its UTC deadline, and a report preparation status after submission. The V3 `/participant/results` route resolves its approved immutable revision. Administrator translation review uses `PUT /admin/questions/{code}/translation`. Administrator report controls accept a draft revision ID, a bilingual commentary update, and `?language=ml` for the Malayalam PDF. Provider settings and synthetic tests are under `/admin/ai`.

All application endpoints use `/api/v1`. Administrator requests use a bearer JWT. Participant requests use a separate challenge-scoped bearer credential. Token endpoints return new credentials in the response body. Results and session endpoints use `Cache-Control: private, no-store`.

| Area | Methods and paths relative to /api/v1 |
|---|---|
| Authentication | POST `/auth/login`, `/auth/refresh`, `/auth/logout`, `/auth/change-password`, `/auth/totp/setup`, `/auth/totp/enable`. GET `/auth/me`. |
| Dashboard | GET `/admin/dashboard`, `/admin/dashboard/statistics`. |
| Challenges | GET and POST `/admin/challenges`. GET `/admin/challenges/{id}` and `/{id}/live`. POST `/{id}/cancel`, `/{id}/archive`, `/{id}/expire`, `/{id}/invite` under the same group. DELETE `/admin/challenges/{id}`. |
| Participant | POST `/participant/enroll`, `/participant/join`, `/participant/consent`, `/participant/preferences`, `/participant/start`, `/participant/answer`, `/participant/skip`, `/participant/submit`, `/participant/withdraw`, `/participant/deletion-request`. GET `/participant/session`, `/participant/question`, `/participant/results`. |
| Question bank | GET and POST `/admin/questions`. GET, PUT and DELETE `/admin/questions/{code}`. DELETE retires a question. |
| Templates | GET and POST `/admin/templates`. PUT `/admin/templates/{id}`. |
| Settings and audit | GET and PUT `/admin/settings`. GET `/admin/audit-logs`. |
| Reports | GET `/admin/reports`, `/admin/reports/{id}`, `/admin/reports/{id}/pdf`. POST `/admin/reports/{id}/analyse`, `/review` and `/notes` under the same report. |
| Reveal | GET and POST `/admin/challenges/{id}/reveal`. POST `/admin/challenges/{id}/revoke-reveal`. |

`GET /health/live` and `GET /health/ready` are public outside the version prefix. The authorized development OpenAPI document is at `/openapi/v1.json`. The application does not expose OpenAPI in production.

Challenge listing accepts `search`, `status`, `sort`, `page` and `size`. Reports and audit accept `page`. The question bank accepts `search`, `category` and `page`. Lists return `items`, `total`, `page` and `size`. Enums are returned as named strings, and times are ISO-8601.

Join accepts an invitation and an optional recovery key. The browser creates the recovery key before exchanging the invitation to support a lost response. Consent requires the current notice version and separate Boolean controls. Answers carry the current presentation UUID and option IDs. Repeating a confirmed answer returns the current state. Repeating submission retains the original report job. A stale or cross-session question never adds an answer. Result access checks the grant at request time and returns 403 for private content.

Enrollment accepts `participantName`, `recoveryKey`, `consent`, `language` and `timingMode`. The optional legacy accommodation value remains accepted. With valid consent it starts a 30-question V3 session atomically and returns its participant token. Repeating the request with the same recovery key reuses the session.

Previously created V2 homepage sessions retain `quickReflection.highlights` during authenticated access. V3 uses temporary reviewed access for both entry paths.

The WebSocket hub is `/hubs/challenge`. It uses authenticated participant and administrator schemes. An administrator may watch one challenge or dashboard changes. After any event the browser fetches its scoped REST view. Events carry no response text.
