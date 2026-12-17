# Test03 consolidated results,version2

This is an analytical union of separate historical and continuation batches,not an uninterrupted 384-request run. The scientific configuration and frozen 53-common/28-secondary concept inventory are unchanged. Assessment is source-based and agent-assisted;there is no human-expert gold or population-level claim.

| Classification | Actual count |
| --- | --- |
| Planned original slots | 384 |
| Previous recorded | 205 |
| New recorded | 165 |
| Total recorded | 370 |
| Original initialized outcomes unavailable | 14 |
| Still unstarted | 0 |

## Batch provenance

| Batch | Run identity | Start UTC | Finish UTC | Recorded |
| --- | --- | --- | --- | --- |
| previous | 8099046c-daa7-47d4-92b9-77b5cb3aeebd | 2026-12-14T23:23:17.4851777Z | 2026-12-15T00:02:50.2618849Z | 205 |
| remaining165 | 36dc759a-455c-4c28-8b5f-ef2e648a5f14 | 2026-12-15T04:55:20.0618257Z | 2026-12-15T06:03:25.1239997Z | 165 |

Original request orders,source run identifiers,and prior failed outcomes are retained in combined-view.json and measured-requests.csv. Unavailable outcomes contribute to neither success nor failure denominators. No historical failed/unknown operation was retried.

## Availability and execution

| Arm | Executed / planned | Usable | Clean | Technical failed | Pending | Known USD |
| --- | --- | --- | --- | --- | --- | --- |
| db_only | 123/128 | 45/123 (36.6%) | 123/123 | 0 | 0 | $0.0000000 |
| direct_llm | 123/128 | 122/123 (99.2%) | 122/123 | 1 | 0 | $1.1431940 |
| hybrid | 124/128 | 122/124 (98.4%) | 108/124 | 1 | 31 | $3.0253053 |

Clean means no application/sample failure,not perfect semantic coverage. Expected database-only misses remain legitimate completed database-only executions. Pending usable content is counted as available and separately non-clean.

## Semantic and linguistic assessment

| Arm | Common concept occurrences | Secondary concept occurrences | English definitions |
| --- | --- | --- | --- |
| db_only | 131/362 (36.2%) | 0/187 | 108/131 |
| direct_llm | 342/362 (94.5%) | 79/187 | 839/839 |
| hybrid | 324/364 (89.0%) | 55/188 | 658/739 |

| Published unique binding kind | All classes N | Correct | Partial | Incorrect | Unsupported | Context dependent | Not assessable | Strict numerator / denominator |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| translation | 1451 | 1409 | 19 | 0 | 4 | 19 | 0 | 1409/1428 |
| definition | 1451 | 1341 | 23 | 0 | 4 | 20 | 63 | 1341/1364 |
| identity | 60 | 60 | 0 | 0 | 0 | 0 | 0 | 60/60 |
| morphology | 271 | 271 | 0 | 0 | 0 | 0 | 0 | 271/271 |

Strict quality excludes unsupported,context-dependent and not-assessable classes from its denominator;those counts remain visible. Missing definitions reduce availability and are not automatically incorrect. Occurrence-weighted and arm-specific tables accompany the global unique counts. Exact complete binding matches alone permit judgment reuse. Source sense,translation,English definition and all usage/register/domain notes are jointly bound.

The complete assessment covers 2274 distinct bound items,including raw candidates that were not published. Raw producer identity/form assertions are separately reported in raw-assertion-review.csv and candidate-lineage.json;their quality is not substituted for returned-content quality. The historical V05-S1 screw-up/narrow-eye concept family remains operationally broader than literal complete closure;partial-eye-closure bindings require manual review.

## Verification decisions and publication

| Measure | Actual |
| --- | --- |
| candidateDecisions | 1726 |
| independentlyCorrect | 1669 |
| independentlyIncorrect | 0 |
| passPrecision | 1 |
| validDefinitionsWithheld | 57 |
| incorrectDefinitionsWithheld | 0 |
| limitation | No independently incorrect candidate class;recall/specificity not estimated and no causal verifier benefit inferred. |

| Decision finding | N |
| --- | --- |
| correct_acceptance | 1625 |
| pending_review | 28 |
| uncertain_acceptance | 57 |
| disputed_rejection | 16 |

A pass/review/reject is evaluated against the original request-bound candidate,not guessed from a later gloss. Canonical unique null-definition matching alone confirms withholding. Verifier overhead is measured,not proof that verification caused higher quality. Recall/specificity remain not estimable where required classes are absent. Rejected and withheld candidates are retained in candidate-lineage.json and verifier-review.csv.

## Latency and accounting

| Arm | All-outcome median / P95 seconds | Physical attempts | Input / output tokens | Reasoning subset | USD / executed |
| --- | --- | --- | --- | --- | --- |
| db_only | 0.216 / 0.460 | 0 | 0 / 0 | 0 | $0.0000000 |
| direct_llm | 10.831 / 18.173 | 246 | 62082 / 101903 | 20723 | $0.0092943 |
| hybrid | 23.387 / 73.615 | 649 | 659902 / 193345 | 42995 | $0.0243976 |

Response timers exclude database creation and fixture preparation. Direct first-usable time is completion-boundary fallback,not streamed first token. Reasoning tokens are already a subset of output and are not added twice. Count endpoints have zero configured price and remain physical attempts. Costs are configured rate calculations,not provider invoices.

Known total $4.1684993. Positive unresolved generation reservations total $0.0435250. Initial-prefix unknown zero-price count records remain separately documented. Neither a missing receipt nor actualUsd=0 on a count record establishes settlement of a generation.

## State,category,reuse and offline break-even

The full matched-state tables use the six frozen selected lemmas and actual denominators. Complete all-arm/all-state sensitivity has 22 complete blocks. Category comparisons are limited to actual empty-state observations. Canonical reuse of preloaded fixtures is a database reuse proxy,not an observed longitudinal cache experiment. Provider prompt-cache receipt tokens are reported separately.

| Verb / query | Direct N | Hybrid cold N | Reuse N | Offline crossing n |
| --- | --- | --- | --- | --- |
| V01 / basteln | 1 | 1 | 1 | 4 |
| V01 / bastelst | 1 | 1 | 1 | 6 |
| V05 / kneifen | 2 | 1 | 2 | 4 |
| V05 / kniff | 2 | 2 | 2 | 5 |
| V08 / sollen | 2 | 2 | 2 | 5 |
| V08 / sollte | 2 | 2 | 2 | 5 |
| V10 / aufheben | 2 | 1 | 2 | 4 |
| V10 / aufgehoben | 2 | 2 | 2 | 4 |
| V16 / erkundigen | 2 | 2 | 2 | 4 |
| V16 / erkundigst | 2 | 2 | 2 | 5 |
| V18 / streichen | 2 | 1 | 2 | 6 |
| V18 / strich | 2 | 1 | 2 | 9 |

The offline model assumes fixed prices,sufficient future coverage,successful persistence and no further enrichment. It uses no extra provider calls and is not observed repeated reuse. Historical-stage plots are descriptive because case/state/scenario mixes differ.

## Dissertation interpretation

Report availability,semantic coverage,quality exclusions,latency and cost together. Completion of additional workload does not by itself establish an improvement:the configurations are intentionally identical and batch timing differs. Discuss verifier false withholding and partial publication from original lineage evidence;do not present selected high precision as exhaustive coverage. Preserve all prior reports and use this versioned analytical view alongside the interruption account.
