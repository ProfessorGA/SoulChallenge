# Optional AI configuration

Default `Ai__Enabled=false` and `Ai__AllowExternalProcessing=false` keep all analysis local. The deterministic report is available independently of AI.

V3 supports deployment-configured providers, including `Ai__Providers__gemini__Model` and `Ai__Providers__openai__Model` with the corresponding `ApiKey` and optional `BaseUrl`. The original single-provider variable names remain supported. Deployment permission governs the administrator controls. The dashboard uses a synthetic connectivity test and displays anonymous quota usage and fallback status.

With both live-sharing and AI consent, a challenge can send one debounced live batch after twelve confirmed answers. The final report has its own optional enhancement. Outbound requests contain allowlisted categories and counts with temporary reference aliases. Raw prompts, options, answers, names and identifiers stay in the service.

| Variable | Use |
|---|---|
| `Ai__Enabled` | Enable the enhancement subsystem. |
| `Ai__AllowExternalProcessing` | Permit outbound processing after an operator reviews the provider. |
| `Ai__Provider` | `disabled`, `rulebased`, `gemini` or `openai`. `mock` is restricted to a testing environment. |
| `Ai__BaseUrl` | Optional HTTPS API base. Gemini is restricted to the official hostname. An OpenAI-compatible host must support the configured Chat Completions request. |
| `Ai__ApiKey`, `Ai__Model` | Provider credential and eligible model ID. Configure the credential through the backend secret store. |
| `Ai__TimeoutSeconds`, `Ai__MaxRetries`, `Ai__DailyRequestLimit` | Defaults 15 seconds per attempt, 2 retries and 20 outbound attempts per UTC day. The example environment shows 30 seconds for providers that need a longer response time. |

The outbound envelope contains category-level counts and ephemeral evidence IDs. It excludes names, raw answers, notes, timestamps, internal report IDs and question text. A strict parser accepts only a bounded JSON object with approved wording and known references. The provider can choose relevant prompts and arrange them. Free-form assessments are excluded. Consent is checked per outbound attempt and before saving. Revoking AI consent deletes stored optional commentary. A timeout, an invalid response, quota exhaustion or circuit break leaves the deterministic report available.

Check plan eligibility, rates, regional availability, training and retention policies, permitted processing and model licensing before enabling a provider. A Gemini unpaid account can have different data-use terms from a paid account. OpenAI-compatible providers apply their own terms. [Gemini terms](https://ai.google.dev/gemini-api/terms) · [Gemini pricing](https://ai.google.dev/gemini-api/docs/pricing) · [Gemini regions](https://ai.google.dev/gemini-api/docs/available-regions) · [OpenAI data controls](https://platform.openai.com/docs/guides/your-data)
