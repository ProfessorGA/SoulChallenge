# Known limitations

- The shipped Malayalam question translations are draft translations. Administrators can review them and publish a new version. The PDF implements complex-script shaping with an embedded Noto font. Automated browser coverage uses Chromium.

- The original reflection questions have no established psychometric or clinical validity. Adaptive sets differ between participants and have no established statistical equivalence.
- One Render instance is supported with the current SignalR group model. Free-tier spin-down can delay initial connections and event delivery. Participant progress and visibility are recovered from PostgreSQL. A disconnected participant may show as online until the presence lease expires.
- Reports show count-based coverage and item-specific evidence. Optional AI selects approved reflection wording from anonymous coverage. The production AI feature is disabled pending provider terms verification, and live Gemini and OpenAI-compatible endpoints were not exercised.
- Previous question versions remain available for administrator preview. The static seed is discoverable in the public repository.
- This version supports TOTP enrollment and sign-in. A recovery-code self-service flow and multiple administrator registration are outside the delivered scope.
- HTTP requests enforce a revoked administrator refresh session immediately. Existing administrator WebSocket connections carry event metadata and close when their short-lived JWT expires. Use host-side logging configuration that excludes health-incompatible or sensitive query recording.
- Chromium is the automated browser target. Safari and Firefox are outside this verification.
- Production uses Vercel Hobby, Render Free and Neon Free. Availability and capacity depend on the provider plans. The operator is responsible for published privacy contact details, backup retention and ongoing plan eligibility. See [deployed services and operations](DEPLOYMENT.md).
