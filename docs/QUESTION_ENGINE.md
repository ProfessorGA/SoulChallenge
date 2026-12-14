# Question engine

## V3 selection

V3 uses a [300-item bilingual bank](../database/seed/questions.v3.json). The planner assigns two core items to each dimension, then selects five adaptive, six cross-context, two clarification and one final reflection item. The format totals are 12 situational judgement, 7 single choice, 4 multiple selection, 4 stance, 2 ranking and 1 reflection. Phase-specific capacity and a constrained core format plan make the remaining slots feasible. Context and confirmed evidence rank eligible candidates. HMAC tie-breaking and versioned set reservations preserve variation and retry safety.

## V1 and V2

The [V2 bank](../database/seed/questions.v2.json) contains 150 supplied prompts, 10 per category. Options have stable IDs. The exclusive “None of these” option carries no evidence tag. The initializer validates the source definitions, inserts missing immutable version 1 rows, and checks the imported definitions against the source. The [V1 bank](../database/seed/questions.json) remains available for V1 challenges.

| Standard format | Positions |
| --- | ---: |
| Situational judgement | 6 |
| Single choice | 3 |
| Multiple selection | 2 |
| Yes, no or depends | 2 |
| Priority ranking | 1 |
| Reflection | 1 |

Positions 1–4 cover two distinct general topics and two distinct relationship topics. Positions 5–8 can follow the most recent confirmed priorities. Positions 9–12 broaden coverage. Positions 13–14 include one context question, with preference for related answered topics and neutral choices when needed. Position 15 is the reflection. The solver checks each choice against the remaining formats and a neutral context path. It ensures at least 10 distinct categories, four from each main group and at most two questions per category. Skip and timeout responses follow neutral branches. Custom lengths from 5–25 keep the category cap and closing context and reflection, with flexible format counts. A bank that cannot satisfy these rules returns a configuration error.

At start, the server pins the V2 question versions and template focus and stores a random 256-bit seed. HMAC-SHA256 determines tie-breaking and shuffled option order. Binary stance and reflection options keep their authored order, and “None of these” remains at the end. The sampler considers question usage in the latest 100 submitted V2 sessions. The final selection reserves a sorted-set fingerprint transactionally and records the sequence fingerprint. Already presented questions remain fixed. If up to 32 final choices are exhausted, the engine records a reused set with a distinct reservation key so the session can finish.

The server persists the presentation time, original deadline, ordered option snapshot and confirmed answer IDs. Retries and reconnections restore the current question and deadline. Participants can use a longer response window and skip any question. Their API returns only the current prompt and public choices. The static seed can be read in this public repository.
