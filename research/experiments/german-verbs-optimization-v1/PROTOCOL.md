# Five-condition Hybrid optimization experiment

Approved on 2026-12-14 (Europe/Berlin): 30 requests in each of five independent conditions, 150 requests total, USD 10 aggregate ceiling, four-hour validity. Approval starts at 2026-12-13T23:20:05Z and expires at 2026-12-14T03:20:05Z. This document and archived observations do not authorize any future paid execution.

## Fixed design

Six source-reviewed cases (lernen, lernst, schlafen, schläfst, können, kann), five repetitions each, Hybrid only. Every trial creates a new empty PostgreSQL database on the approved disposable cluster at 127.0.0.1:55480. All databases are retained; the application database is outside this experiment. Reference facts and scoring rules are inherited unchanged from the earlier pilot, frozen before seeing these outputs. The application-service boundary includes resolution, verification, persistence and PostgreSQL reread, but excludes database creation and initial dispatch-gate initialization.

A: exact pre-concise core/verifier prompts from the original thesis source freeze; Sol generation, medium reasoning.
B: concise core/verifier prompts; otherwise A.
C: A prompts, generation reasoning low; otherwise A.
D: A prompts, Luna generation medium; otherwise A.
E: A prompts, explicit provider prefix caching with 30-minute TTL; otherwise A. A semantically equivalent developer/user input layout is required for the cache breakpoint and is part of this intervention. No padding or extra paid warmup is used. Cache writes and reads occurring within the 30 requests both count.

Mapping stays Luna/none and independent verification stays Sol/medium in all conditions. Token limits, quality validation, source meanings, translations and per-translation definition requirements remain intact. Missing or held definitions stay pending; a resolved status is not proof of complete published definitions. Independent arms are not cumulative. No application defaults or .env settings change.

## Accounting and safety

run-sequence.ps1 accepts a private one-shot grant and creates one finite child approval at a time. Every child inherits the same absolute expiry. Its cap is the remaining part of USD 10 after reconciling all earlier children. Any unknown billing, unavailable journal, accounting mismatch, cancellation or incomplete request count stops the sequence; the active child's remaining ceiling is disclosed if reconciliation is impossible. No automatic replay is authorized. Child approvals, private journals and local connection material are excluded from the repository archive.

Provider usage partitions input into ordinary, cache-read and 30-minute cache-write tokens. These classes are disjoint. Reasoning tokens are already included in output tokens. An ordinary-price counterfactual charges the exact same recorded input/output usage at pinned uncached rates; its difference from settled cost measures arithmetic cache savings including write premiums, not a prediction of uncached response behavior or quality. Prices are pinned in conditions.json. Cached costs round upward to eight decimal places to match durable accounting; reservations use the most expensive allowed input class. Validated receipts are written atomically with settled attempts into bounded job context and reread into research exports. The ordinary runtime keeps its existing behavior.

## Analysis plan and limits

Report all requests and failures; do not silently retry or exclude unsuccessful samples. Preserve the earlier frozen selected-concept rubric without retuning. Its coverage and query-surface linkage are descriptive additions to unchanged raw category scores. Raw precision counts unlisted extra glosses as unmatched, which does not establish linguistic errors; the legacy full grammatical-slot reference exceeds the lazy core/form projection. Do not present these raw scores as adjudicated semantic or morphology quality. Separate unbilled input-count failures from unknown paid generations. Compare total known cost, input/output/reasoning tokens, request latency p50/p95/mean, first usable latency, physical provider count/generation calls, unknown billing, frozen-reference precision/coverage, translation counts and published/held definition counts. Report conditional latency for clean resolved samples separately from all-request latency. Paired per-case/repetition differences help interpret variability; six simple cases do not establish exhaustive German verb coverage.

Conditions run in the requested A–E order. This sequential order confounds load, time and provider cache warmth; these are exploratory measurements, not randomized causal or final thesis claims. Provider cache hits are separate from dictionary database cache hits, since every trial database begins empty. Rewording and synonym variation cannot establish meaning completeness. Preserve raw exports and apply the same analysis to all arms.

## Sources checked before execution

- [Luna model and prices](https://developers.openai.com/api/docs/models/gpt-6-luna)
- [Sol model and prices](https://developers.openai.com/api/docs/models/gpt-6.2-sol)
- [Explicit prompt caching and usage accounting](https://developers.openai.com/api/docs/guides/prompt-caching)
- [Input token counting with cache breakpoints](https://developers.openai.com/api/reference/resources/responses/subresources/input_tokens/methods/count)

Access date: 2026-12-14 (Europe/Berlin).
