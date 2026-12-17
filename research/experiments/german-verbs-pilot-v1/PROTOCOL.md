# German verb comparative pilot v1

Prepared on 2026-12-12 before measured model output. This is a feasibility pilot, not a population-wide thesis conclusion or human-adjudicated gold standard.

## Questions and scope

Compare canonical database lookup, an independent Direct LLM, and the current LexiLoop Hybrid at the application-service boundary. Measure supported lexical identity, required query forms, selected translation-concept coverage, request latency, first usable result, physical provider attempts, measured tokens and settled/unknown USD cost. UI, authentication, user learning, optional detail enrichment, grammar completeness and network round-trip latency are outside this pilot.

The four convenience-selected lemmas cover a regular verb (lernen), vowel-changing irregular verb (schlafen), modal with a first/third-person ambiguous form (können/kann), and separable verb with participle (anrufen/angerufen). They are deliberately small and must not be presented as representative of all German verbs.

## Frozen inputs and evidence

plan.json owns 12 cases, 3 snapshots, 3 arms, 3 repetitions, and cold/repeated/concurrent scenarios. Each repetition has 1 cold, 3 sequential repeated, and 3 concurrent observations per case/arm. Total: 324 isolated trials and 756 measured requests. DB-only subset: 108 trials and 252 requests. Each trial creates a new database; repeated/concurrent samples share only that trial's state. The scenario name cold describes the first request in a fresh trial, which may have a declared preloaded snapshot.

Eight cases start empty: infinitive and one form for each lemma. Four cases use learning data for lernen: preloaded infinitive, preloaded form, deliberately incomplete core (learn present, study absent), and English reverse lookup (learn). Reverse lookup is tested with a preloaded owner only; cold English discovery is not covered. The controlled snapshot contains only the two selected learning senses, not a claim of exhaustive dictionary completeness.

Reference facts are sourced from the independently published dictionaries/conjugation tables linked in plan.json; access date 2026-12-12. Short lexical facts and newly written snapshot definitions are retained, not copied articles or provider-generated answers. source_reviewed means source review by the agent, not human sign-off. The project's variant convention is a mapping from linguistic evidence, recorded separately from dictionary labels. Present-tense table rows are used instead of the erroneous subjunctive prose summaries on the conjugation site. A broader reference requires its own independent review and new version.

## Outcomes and scoring fixed before observations

Primary lexical outcomes are identity/POS agreement, required atomic form-slot coverage, and the required translation concepts in rubric.json. A concept is covered when an accepted normalized gloss appears under the expected owner; synonyms within that concept do not require multiple distinct meanings. NFC, trimming, lowercase and removal of a single leading English infinitive marker are the only concept normalizations. This measures lexical-string concept coverage, not contextual semantic equivalence. Missing answers retain the denominator.

The existing scorer's precision/coverage/exactMatch fields remain exported unchanged as secondary closed-reference agreement. They must not be called adjudicated linguistic precision: valid unlisted senses, repeated glosses across different senses and alternative wording can be counted as unmatched. Definitions are deliberately unscored and exported to definitions-review.csv for independent adjudication. Extra glosses require later source review; absence in this compact reference is not proof of error. No output-driven reference changes are allowed within v1. A correction requires a new version and a documented reanalysis.

The incomplete usable-core case measures the current retrieval boundary. Returning its existing translation without automatically filling every absent sense can be expected behavior; it is not evidence that the whole lexical entry is complete. DB-only misses on empty snapshots are successful executions with zero lexical coverage, not infrastructure errors.

Latency uses monotonic per-request timing. Database creation, migrations, snapshot insertion and explicit Hybrid readiness happen before measured requests. Some runtime/JIT/OS/connection-pool warming remains; order rotates by repetition, not randomization. Repeated/concurrent samples are correlated and are not independent lexical items. Report per-case and per-snapshot strata as well as arm/scenario aggregates. Do not report statistical significance from 756 nominal requests.

## Runtime, retention and authorization

All mutations are confined to newly named lexiloop_benchmark_* databases on the previously approved test server at 127.0.0.1:55480, user lexiloop_test, exact TEMP/lexiloop-benchmark-phase3-20261212/cluster directory. The shared creator verifies actual server identity and applies current migrations before seeding. Original application database, user rows and saved vocabulary are not used. Databases and artifacts are retained; this task performs no reset, deletion, repair or production migration.

DbOnlyPilot constructs only the current EF dictionary store and projector. It does not load .env, construct a provider/transport, or register AI orchestration. Its measured_db_only mode distinguishes actual PostgreSQL observations from synthetic fixtures. It derives only the DB-only arm from the frozen plan without changing cases/scenarios/repetitions.

Paid execution uses the existing benchmark-run command and its separate one-shot approval. The disabled template pins the entire plan and current profiles but grants no permission. Before it can run, the user must approve a finite total USD allocation, expiry, provider access and this disposable target. The normal application's uncapped Development setting does not supply a finite research allocation. Unknown billing stops further paid research and is not retried.

Frozen model settings are in profiles.json; current public model/pricing documentation was checked on 2026-12-12. Mapping uses gpt-6-luna; Content and Direct both use gpt-6.2-sol. Direct ignores the snapshot and has one input-count and one generation per request; Hybrid retains its independent verifier and canonical persistence. This compares systems, not identical call counts.

Full Direct arm: 252 generations + 252 input counts. At 4096 output tokens and USD10/million output tokens, its maximum output reservation alone is USD10.32192, excluding input and all Hybrid calls. Typical settlement can be lower; total Hybrid demand is data dependent. A proposed USD25 combined cap is a stopping limit, not a guaranteed total estimate. If the cap/expiry stops a run, preserve and analyze it as incomplete; do not silently increase or resume it.

## Reproduction

From the repository root, build the local DB-only driver and run:

```powershell
dotnet run --project .\research\experiments\german-verbs-pilot-v1\DbOnlyPilot -- .\research\experiments\german-verbs-pilot-v1\plan.json 55480 (Join-Path $env:TEMP 'lexiloop-benchmark-phase3-20261212\cluster') <new-output-parent>
node .\research\experiments\german-verbs-pilot-v1\analyze.mjs <run.json> .\research\experiments\german-verbs-pilot-v1\rubric.json <new-analysis-directory>
```

Existing benchmark-validate checks the frozen plan. benchmark-prepare creates a disabled approval; benchmark-run requires the subsequently approved file and writes run.json, samples.csv, calls.csv, quality.csv and summary.csv. analyze.mjs accepts only a matching source-reviewed measured/live run and creates new concept and definition-review exports without overwriting prior output. Original measurements are retained in a local TEMP artifact directory; exact portable non-secret JSON/CSV copies are archived under this experiment's observations/ directory and linked from RESULTS.md. Operational approvals, credential files, database binaries and private journals are not copied. Archive wanted research files before removing the optional workspace. Removing this entire experiment/research workspace does not change application behavior.

## Preparation authoring note

During the separate DB-only preparation run, before any result was inspected or paid call made, a reference-authoring correction removed the ungrammatical unused alternative "to can" from the können translation facts. The preparation run retains its exact earlier plan in run.json; no observation was rewritten. Its können cases start empty, so this alternative cannot affect their score. The full comparative approval contains the corrected plan, frozen before its first model observation. Only the full comparison is eligible for a within-run three-arm comparison; the earlier DB-only run is preparation evidence.

## Instrument preparation correction before the comparative run

The first all-arm attempt is retained as aborted instrument preparation. Its first Direct response failed invalid_owner under an underconstrained schema; POS and variant enums were subsequently aligned with the already-existing observation validator. Its first Hybrid operation failed chain_budget_limit before a core-generation attempt could be created: the legacy USD0.05 owner ceiling was below the USD0.054635 current-model reservation. The run-wide budget then incorrectly classified the abandoned pre-dispatch reservation as unknown. Five durable attempts exist, all settled: three input counts and two generations. No core generation was dispatched. This conclusion follows the durable journal plus provider dispatch ordering; no original audit record is edited.

The corrected research-only adapter explicitly uses the approved Development per-owner/query monetary policy inside the same finite global research cap. All nonmonetary runtime gates and true unknown-billing stops are preserved. Synthetic regression testing uses a content-model reservation above USD0.05 and a separate mapping model. No application source or runtime setting is changed.

The corrected comparison uses a new one-shot allocation under the existing user-approved USD25 total, with the original expiry unchanged and the full earlier accounted envelope USD0.0674672 withheld conservatively. Its cap is therefore USD24.9325328. Prior actual settled usage is USD0.0128322; the withheld pre-dispatch reservation is USD0.054635. These are separate accounting values, not an invoice. This new experiment is not a retry of an uncertain dispatched generation. The corrected run repeats the entire frozen plan; aborted and completed observations are not pooled.

## Analysis and environment clarification

Analyzer v2 separates returned-payload/identity presence from clean execution status: valid partial answer facts retain their coverage even if an operation also reports failure. Missing answers retain the denominator. The resolved column counts clean resolved requests; payloads counts any returned owner. Latency summaries use clean executions and must be read alongside failure counts. This corrects metric consistency without changing references, normalization, model settings or measured requests. Earlier preparation exports predate the added metadata/column; neither preparation run has a failed sample with a returned owner, so their reported fact metrics are unaffected.

The shared disposable database creator sets Pooling=false for these research connections. Setup/migrations are excluded, but lookup/persistence connections are unpooled. These timings therefore do not establish latency for deployments with different connection-pooling, worker-polling, authentication, browser or network settings. The independently running user API is left alone; unrelated provider/network load is not controlled by this pilot.

## Interpretation boundaries confirmed by the pilot

The harness starts the query processor only; it does not start a web host or other hosted post-response enrichment/assessment workers. Reported costs/latency cover this compact query-core path. The verifier is a separate request to the same content-model family; its errors can be correlated with generation, and it is not independent linguistic gold. Provider-cache discounts are not included: known settlements require zero cached/cache-write tokens.

The current compact resolution contract intentionally stores a generic inflected alias with null grammatical slots; it does not duplicate every infinitive as a word_forms row. Therefore the frozen detailed form-slot reference score measures metadata availability/contract shape in this core response. It must not be interpreted as German grammar accuracy. Keep the original score and report surface-form-to-owner linkage separately; do not rewrite the frozen reference to inflate this score. Detailed grammar retrieval is outside this pilot.
