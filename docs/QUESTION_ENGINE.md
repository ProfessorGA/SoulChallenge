# Question engine

The built-in bank seeds 104 original scenarios across 13 categories and six response formats. See [questions.json](../database/seed/questions.json) for the actual definitions, answer options and interpretation mappings.

On each presentation the server ranks active definitions by question phase, coverage so far, adaptive branch and related references, template focus and a seeded SHA-256 key. Standard positions 1–4 favour distinct introductory categories, 5–10 look for trade-offs at intermediate difficulty, 11–13 favour complex ones, 14 favours a related context, and 15 favours a reflection candidate. The tie-breaker and option shuffling are stable for the same inputs. Rating and binary response order remains stable.

A presentation retains the versioned definition, ordered options, server presentation time and deadline. Confirmed answer IDs are checked against that version and position. Changing the bank affects eligible future selections. Questions and options shown to participants omit branch rules, indices and future choices.

A standard session uses 15 positions at 30 seconds each. Administrator settings and participant timing accommodations support extended windows. Timeout changes coverage and presents the next scenario. Selected but unconfirmed responses stay in browser memory until the participant confirms.
