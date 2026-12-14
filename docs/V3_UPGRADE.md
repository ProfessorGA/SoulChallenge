# V3 upgrade

Standard V3 assessments use 30 questions across eight dimensions. The first 16 positions cover each dimension twice. Adaptive, comparison and clarification items follow. Position 30 is the final reflection. V2 quick assessments and V1 historical records retain their original behaviour.

Each challenge pins the question-bank version and the exact item versions. V3 migrations add language and timing fields, a consent-controlled live snapshot and immutable report approval links. The initializer imports and verifies existing and new question versions idempotently.

English and Malayalam share question IDs, options, analysis evidence and deadlines. The administrator can review draft translations, inspect the automatic bilingual Soul Summary and decide when to share an approved revision.

- [Localization](BILINGUAL_LOCALIZATION.md)
- [Timing](QUESTION_TIMING.md)
- [Soul Summary](SOUL_SUMMARY_ENGINE.md)
- [Validation](ASSESSMENT_VALIDATION.md)
- [Production rollout](DEPLOYMENT.md)
