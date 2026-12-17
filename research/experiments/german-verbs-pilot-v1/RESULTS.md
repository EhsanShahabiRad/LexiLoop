# German verb pilot: measured comparison

Completed execution on 12 December 2026: **324 initialized trials, 756 recorded requests, 3 repetitions, 12 cases and 4 lemmas**. Corrected run:7751b4f8-f066-42fa-93e5-11af21f8bb23. Time in Europe/Berlin:12 Dec 2026, 19:35:04 to 12 Dec 2026, 21:20:41; raw UTC timestamps remain in run.json.

**Hybrid did not pass every lookup.** All trial/sample slots were executed, but30 Hybrid requests in12 trials failed with context_limit; the CLI correctly retained incomplete_trial and returned a nonzero result. No budget stop, cancellation, unpriced generation or unknown-billing generation occurred in this corrected run. This is a feasibility pilot, not human-adjudicated gold or a thesis-wide linguistic conclusion.

## Main comparison

Every arm has the same252 requests and initial-state distribution. Clean execution includes a valid not_found response; a returned lexical payload is counted separately. Selected-concept coverage includes all required observations, including misses/failures.

| Arm | Requests | Clean executions | Returned payloads | Failed requests | Selected-concept coverage | Calculated USD |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| DB-only | 252 | 252 | 84 | 0 | 35.0% (147/420) | 0.0000000 |
| Direct LLM | 252 | 252 | 252 | 0 | 89.8% (377/420) | 1.9951640 |
| Hybrid | 252 | 222 | 222 | 30 | 77.9% (327/420) | 2.6658602 |

The current Hybrid is more expensive than Direct for this three-request-reuse mix and has higher cold/concurrent latency. Separate verification, larger contexts and persistence incur work; caching helps later repeated lookups. These are measured results for this configuration, not a universal ranking. DB-only returns stored data and cannot recover missing words from the empty snapshots.

## Latency

Seconds; clean executions only. Failed request counts above and below must be considered alongside latency. A first request in a fresh trial may use a declared preloaded snapshot; cold does not imply every initial database is empty.

| Arm | Scenario | Clean / requested | Mean s | P50 s | P95 s |
| --- | --- | ---: | ---: | ---: | ---: |
| DB-only | cold | 36/36 | 0.35 | 0.29 | 0.69 |
| DB-only | concurrent | 108/108 | 0.35 | 0.29 | 0.56 |
| DB-only | repeated | 108/108 | 0.32 | 0.29 | 0.59 |
| Direct LLM | cold | 36/36 | 8.79 | 8.86 | 14.51 |
| Direct LLM | concurrent | 108/108 | 11.31 | 9.99 | 21.65 |
| Direct LLM | repeated | 108/108 | 8.84 | 9.01 | 13.03 |
| Hybrid | cold | 33/36 | 24.07 | 34.19 | 42.55 |
| Hybrid | concurrent | 93/108 | 22.88 | 33.31 | 40.65 |
| Hybrid | repeated | 96/108 | 8.29 | 1.17 | 39.37 |

For later repeated occurrences (2 and3) on originally empty snapshots: Hybrid returned40 canonical-cache hits and8 failures out of48 requests; its successful median was1.175s. Direct completed48/48 with median8.577s. DB-only completed48 empty lookups with no payload and median0.189s. This subset demonstrates cache reuse while retaining the different coverage/failure outcomes. It is not a matched-success or population inference.

## Coverage by case

Each cell has21 observations (three repetitions across1+3+3 scenario samples). Coverage is membership in the frozen selected English gloss groups, not exhaustive semantic completeness.

| Case | Query | Initial snapshot | DB-only | Direct LLM | Hybrid |
| --- | --- | --- | ---: | ---: | ---: |
| lernen-cold-lemma | lernen (de) | empty | 0.0% | 100.0% | 100.0% |
| lernen-cold-form | lernst (de) | empty | 0.0% | 100.0% | 100.0% |
| schlafen-cold-lemma | schlafen (de) | empty | 0.0% | 100.0% | 100.0% |
| schlafen-cold-form | schläfst (de) | empty | 0.0% | 100.0% | 100.0% |
| koennen-cold-lemma | können (de) | empty | 0.0% | 100.0% | 38.1% |
| koennen-cold-form | kann (de) | empty | 0.0% | 100.0% | 19.0% |
| anrufen-cold-lemma | anrufen (de) | empty | 0.0% | 50.0% | 50.0% |
| anrufen-cold-form | angerufen (de) | empty | 0.0% | 52.4% | 50.0% |
| lernen-warm-lemma | lernen (de) | lernen-warm | 100.0% | 100.0% | 100.0% |
| lernen-warm-form | lernst (de) | lernen-warm | 100.0% | 100.0% | 100.0% |
| lernen-incomplete-core | lernen (de) | lernen-incomplete | 50.0% | 100.0% | 50.0% |
| lernen-warm-reverse | learn (en) | lernen-warm | 100.0% | 95.2% | 100.0% |

Cold lernen and schlafen cases reached all selected concepts in both paid arms. The selected appeal sense of anrufen was usually absent from both systems; telephone-contact alternatives alone do not cover that separately declared group. This is missing selected reference coverage, not proof that every returned gloss is wrong. The deliberately incomplete stored lernen entry remained at50% in DB-only/Hybrid: a usable canonical hit does not automatically repair every absent sense in this core path. Direct generated both selected concepts for that case.

## Verified failure mechanism

All30 failures belong to cold können/kann:13 infinitive-query and17 inflected-query requests. Twelve underlying trials failed, with repeated clients reusing the failed result or concurrent clients sharing it. In every failed trial, core generation settled successfully and the final dispatched attempt was a verifier input-count request reporting4115–4841 tokens. That exceeds the current4096-token verifier input bound; no corresponding verifier generation was dispatched. This is a context-packing failure before independent verification, not unknown billing, API-key failure or exhaustion of the USD25 allocation. The raw counts/roles/job schemas are in calls.csv/run.json.

The next product task is to reduce or batch verifier candidate/context payloads inside the approved token/quality boundaries, then repeat this same frozen pilot under a new bounded run. No token ceiling or quality rule was relaxed to make these results pass, and no production code was changed during this study.

## Form linkage versus detailed metadata

| Arm | Expected owner present | Detailed form-slot record coverage | Cold form-query surface linked to expected owner |
| --- | ---: | ---: | ---: |
| DB-only | 33.3% | 27.8% (105/378) | 0/84 |
| Direct LLM | 100.0% | 88.6% (335/378) | 84/84 |
| Hybrid | 88.1% | 27.8% (105/378) | 67/84 |

The detailed form-slot column is **metadata availability/contract shape, not German grammar accuracy**. Current compact resolution deliberately persists a generic inflected alias with null mood/tense/person/number and does not duplicate each infinitive in word_forms. This was confirmed by both the stored lernst row and the current resolution schema/commit code. Full grammar/details retrieval was not requested. Preloaded controls explicitly contain fuller form metadata. The frozen score is retained rather than rewritten after observation; the surface-to-owner linkage column distinguishes useful lookup mapping from deferred grammatical metadata. Direct also returned additional valid surface-matching finite forms that this compact reference does not enumerate, so raw closed-reference precision cannot adjudicate those as linguistic errors.

## Physical requests, tokens and cost

| Arm | Physical calls | Generations | Input counts | Billed generation input | Output | Reasoning subset |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| DB-only | 0 | 0 | 0 | 0 | 0 | 0 |
| Direct LLM | 504 | 252 | 252 | 128142 | 173888 | 27192 |
| Hybrid | 564 | 276 | 288 | 553507 | 177051 | 22684 |

Corrected run:1068 physical calls,528 generations,540 counts,681649 generation input tokens,350939 output tokens;49876 reasoning tokens are already included in output. Model generations:456 gpt-6.2-sol calls (USD4.6498840) and72 gpt-6-luna calls (USD0.0111402). Prices/profiles are frozen in profiles.json; see the [Luna](https://developers.openai.com/api/docs/models/gpt-6-luna) and [Sol](https://developers.openai.com/api/docs/models/gpt-6.2-sol) model documentation. Costs use measured generation usage and the frozen uncached rates; they are not an independent provider invoice.

Corrected settled cost:USD4.6610242. Earlier paid instrument preparation settled:USD0.0128322. **Total calculated settled cost:USD4.6738564**, below the approved USD25 total. The earlier USD0.054635 abandoned pre-dispatch reservation was conservatively withheld from the corrected allocation; it was not a dispatched generation or an additional settled charge. No new paid run is authorized by the unused allowance.

## Schema and personal-data verification

Read-only checks passed for all324 unique recorded research databases on the approved55480 target. Each has13 applied migrations,31 application tables,408 columns,84 FKs,94 non-primary indexes and85 checks. Every database has0 users,0 user_meanings and0 collection_items. Detailed lexical/source counts are retained in postflight-verification.csv. The original application database was not queried or modified.

## Portable artifacts

- [Corrected run: complete plan/settings/states/answers/calls](observations/corrected-comparison/run.json)
- [Per-request measurements](observations/corrected-comparison/samples.csv), [physical calls](observations/corrected-comparison/calls.csv), [raw reference scores](observations/corrected-comparison/quality.csv), [standard aggregates](observations/corrected-comparison/summary.csv)
- [Version2 concept analysis](observations/corrected-comparison/analysis.json), [case/scenario summaries](observations/corrected-comparison/concept-summary.csv), [occurrence-level concepts](observations/corrected-comparison/concept-samples.csv)
- [Unadjudicated definition review](observations/corrected-comparison/definitions-review.csv), [interpretation/totals](observations/corrected-comparison/interpretation.json), [all-database postflight checks](observations/corrected-comparison/postflight-verification.csv)
- [Provider-free preparation](observations/preparation-db-only/run.json) and its adjacent CSV/analysis files
- [Aborted instrument preparation](observations/aborted-instrument-preparation/run.json) and [additive billing reconciliation](observations/aborted-instrument-preparation/billing-reconciliation.json)

These are exact portable copies inside removable research/. Operational approvals, credential files, private billing journals and database binaries remain outside the repository. No ZIP, commit or push was created.

## Preparation and instrument corrections

The separate provider-free preparation executed108 trials/252 requests, with84 stored-data payloads,168 empty-snapshot misses,0 execution failures and0 provider cost. It is not pooled with the corrected comparison. Its unused to-can authoring alternative was removed before any model observation; the exact earlier plan remains in its raw artifact and cannot affect its empty können observations.

The first all-arm preparation was retained separately. Direct failed invalid_owner under a schema that admitted arbitrary POS/variant strings; the exact discarded field was unavailable. The schema/prompt was aligned with the existing validator. Hybrid then hit a legacy USD0.05 owner ceiling before creating a core-generation attempt. Five durable attempts were all settled (three counts/two generations); code orders preparation before dispatch, proving the abandoned core reservation was not sent. The stopped ledger was not changed/refunded. The corrected adapter uses the approved Development per-owner/query monetary behavior inside the finite research cap, preserves all nonmonetary gates and true unknown-billing stops, and exports that setting. The new one-shot cap was USD24.9325328 with the original expiry after withholding the full prior USD0.0674672 accounted envelope.

## Verification and scientific limits

Research build passed in a temporary output directory; ordinary output was locked by the already running user API, which this task left alone. Research tests:164 passed,8 historical opt-in skips,0 failed. Node analysis tests:2 passed/0 failed, including partial-answer versus execution-failure distinctions, synonym grouping, retained denominators, formula-safe CSV, rejected synthetic/mismatched inputs and no-overwrite behavior. Existing package advisories, seven linked-fixture compiler warnings and the temporary solution-output warning are retained in the complete task report.

The four convenience-selected lemmas, one preloaded reverse query, absence of negative/high-polysemy/homograph/reflexive controls, source review by an agent and unadjudicated definitions limit inference. Selected-concept string coverage is not semantic gold or linguistic precision. Repeated/concurrent samples are correlated. No confidence/significance claim follows from756 nominal requests. Detailed form availability, deferred grammar and surface linkage are separate outcomes.

The harness runs the query processor at the application-service boundary, without UI/auth/network round-trip or other hosted post-response enrichment workers. Disposable connections use Pooling=false. Setup/migrations/readiness are excluded from request timing. Cloud/network load, alias-level model drift, same-model verifier error correlation and unpooled connection costs are not controlled away. The verifier is a separate request to the same content-model family, not independent linguistic ground truth. These timings do not establish production UI latency or throughput.

Recommended next steps:fix the observed verifier context packing, rerun the frozen pilot without changing its reference, then design a larger independently reviewed study with negative controls, cold reverse queries, warm-owner/missing-form cases, high-polysemy/reflexive/homograph verbs and independent review of unlisted glosses/definitions. Preserve code/version metadata and wanted artifacts before removing the optional workspace.
