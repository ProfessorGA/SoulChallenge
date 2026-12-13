# Known limitations

- The questionnaire is an authored reflection tool. Its indices and observations have no established psychometric or clinical validity.
- One Render instance is supported with the current SignalR group model. Free-tier spin-down can delay initial connections and event delivery. Participant progress and visibility are recovered from PostgreSQL. A disconnected participant may show as online until the presence lease expires.
- A report can omit category indices when too few qualifying mapped answers were submitted. Optional AI selects approved reflection wording from anonymous coverage and has no access to submitted answers. Live credentials were not used to test Gemini or OpenAI-compatible hosts.
- Version definitions and derived report data use typed JSONB snapshots. They are managed as aggregates with their parent records. Prior versions are preserved as data; the edit screen lists version numbers and edits the current definition.
- This version supports TOTP enrollment and sign-in. A recovery-code self-service flow and multiple administrator registration are outside the delivered scope.
- HTTP requests enforce a revoked administrator refresh session immediately. Existing administrator WebSocket connections carry event metadata and close when their short-lived JWT expires. Use host-side logging configuration that excludes health-incompatible or sensitive query recording.
- Chromium is the automated browser target. Verify Safari and Firefox against deployed origins before public release.
- Production uses Vercel Hobby, Render Free and Neon Free. Availability and capacity depend on the provider plans. The operator is responsible for published privacy contact details, backup retention and ongoing plan eligibility. See [deployed services and operations](DEPLOYMENT.md).
