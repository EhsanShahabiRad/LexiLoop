# Concise AI output diagnostic — 2026-12-13

The wording change produced lower recorded cost and latency in this eight-request sample with unchanged models and reasoning. It did not reduce the returned inventory. Every generated translation had its own definition assessment. This is not an all-definitions-approved result: five definitions remain withheld by independent quality checks.

## Matched conditions

Compare only the eight cold Hybrid requests in the preceding 30-request diagnostic against eight new cold Hybrid requests: lernen, schläfst, können and kann, two repetitions, three distinct verb lemmas. Every trial starts from an independent empty database. Frozen case/reference/snapshot inputs, model/reasoning profiles, prices, runtime, rate and disposable target match exactly. Direct/DB-only arms were not repeated or included in the cost comparison.

The only runtime intervention is current producer/verifier output wording and its provenance identity. Core-v3 asks for minified JSON, a precise German clause and normally 8–16-word English explanations for each equivalent, with longer text where needed. Every supported sense, equivalent, qualifier and separate definition assessment remains required. Verifier nonpass summaries are concise factual defect clauses. No text is truncated by backend code, no item or output-token bound is lowered, and no quality gate is bypassed. All historical and other prompt constants remain unchanged.

New run: 68c762ec-fe7d-4f90-b3ac-4c43e00d8474, 2026-12-13T20:39:13.1982948Z to 2026-12-13T20:46:10.2644588Z. Fresh consumed authorization: USD1 maximum, one hour; no expired prior approval was reused. Calculated settled usage is USD0.3087322, unknown generations zero. Prices are pinned configuration values, not an independent invoice.

## Results

| Metric | Previous matched Hybrid slice | Concise-output diagnostic | Change |
| --- | ---: | ---: | ---: |
| Requests with lexical payload | 8/8 | 8/8 | unchanged |
| Clean benchmark executions | 7/8 | 8/8 | one fewer reported failure |
| Known calculated total cost | USD0.3246122 | USD0.3087322 | -4.89% |
| Cost per recorded request | USD0.04057653 | USD0.03859153 | -4.89% |
| All-request median | 43.067s | 39.613s | -8.02% |
| Clean-execution median | 42.149s | 39.613s | -6.02% |
| Generation input tokens | 62,375 | 65,660 | +5.27% |
| Generation output tokens | 22,335 | 20,090 | -10.05% |
| Reasoning tokens (included in output) | 3,632 | 3,464 | descriptive variation |
| Physical calls / count / generation | 64 / 32 / 32 | 64 / 32 / 32 | unchanged |
| Selected-concept checks | 10/10 | 10/10 | unchanged |
| Published senses / translations | 39 / 57 | 48 / 73 | larger generated inventory |
| Published definitions | 51/57 | 68/73 | pending values retained |
| Responses with all definitions published | 6/8 | 6/8 | unchanged |
| Mean published English definition words | 15.10 | 11.71 | -22.47% |

All-request latency retains the former pending-review result; clean latency is conditioned on a different successful subset. Cost per clean lexical payload decreased16.78%, but clean lexical payload is not the same as a fully defined or linguistically certified response. Do not select only that favorable denominator.

## Meaning and definition preservation

Read-only audit of all eight new producer candidates found **48 senses,73 translations and73 assessed definition bindings**, with no omitted or uncertain producer assessment. Every one of the73 generated translations received its own explanation. All73 translations were retained in canonical output. The code does not shorten or overwrite accepted stored text; full candidate round-trip tests also cover eight-sense and focused-details payloads.

Independent verification kept two definition parents partial. Three nonpassing definition verdicts trigger the existing per-sense complete-set withholding policy, so five definitions are retained privately rather than published. New canonical definition availability is68/73; this must not be described as73 approved definitions or universal completeness. The eight resolved/clean benchmark statuses measure usable dictionary resolution and do not expose every definition-review gap.

- kann, repetition1: quality_translation_definition_7 rejected for insufficient_evidence; quality_translation_definition_10 reviewed for translation_mismatch. Four canonical definitions withheld across those sense sets.
- schläfst, repetition2: quality_translation_definition_5 reviewed for translation_mismatch. One canonical definition withheld.

[Candidate audit](candidate-audit.json) contains derived source meanings, per-equivalent producer definitions and bounded verdict/reason references; private verifier summaries/full contexts are excluded. Its promptVersion is the unchanged provider-neutral quality-proof identity; the provider instruction identities are separately recorded in execution-metadata.json.

An agent inspected every before/after exported learner explanation and aligned the observed baseline broad-use categories with new counterparts. No broad-use omission was identified in this sample. Exact gloss spellings/equivalent inventories changed, and additional senses remain unadjudicated. [Semantic alignment](semantic-review.json) is a diagnostic review, not independent linguistic gold. Larger counts and10/10 selected-concept checks do not prove all possible meanings or exact semantic equivalence.

## Verification and retained boundaries

- Backend build: passed,32 existing warnings,zero errors. Final backend suite:1583 passed,185 skipped,zero failed. Three initial temporary-output DBML-path failures were resolved with an unchanged private DBML copy, not a source fix.
- Research CLI build: passed,three existing package-advisory warnings. No package/dependency update.
- All eight fresh databases passed read-only checks:13 migrations;31 application tables excluding history;408 application columns;84 foreign keys;94 non-primary indexes;85 checks;zero users,user_meanings andcollection_items. [Postflight](postflight.csv).
- Only127.0.0.1:55480 / lexiloop_test was used. Databases were retained, no existing database was reset/deleted, and the task-started server was stopped. Application database and user processes were untouched.
- Old freeze and prior observations/references remain unchanged. Current source intentionally differs in this task; it is not the old frozen implementation. No commit,push,ZIP or file hashes.

## Evidence and offline reproduction

[Raw run](run.json), [samples](samples.csv), [calls](calls.csv), [quality](quality.csv), [summary](summary.csv), [analysis](analysis.json), [execution record](execution-metadata.json).

From the repository root, recompute analysis without provider/database calls. Use a new final output path; the script refuses overwrite:

```powershell
node .\research\experiments\german-verbs-pilot-v1\observations\concise-output-20261213-awTc4h\analyze-concise.mjs .\research\experiments\german-verbs-pilot-v1\observations\diagnostic-30-20261213-cd2671fb\comparison\run.json .\research\experiments\german-verbs-pilot-v1\observations\concise-output-20261213-awTc4h\run.json .\research\experiments\german-verbs-pilot-v1\observations\concise-output-20261213-awTc4h\rubric.json $env:TEMP\lexiloop-concise-reanalysis-new.json
```

This small sequential before/after diagnostic is not randomized, held out, exhaustive or the full second thesis run. Model output inventory, reasoning usage and provider load vary despite unchanged settings. The observed savings cannot be attributed causally to wording alone with statistical confidence. No further paid call, reasoning/model change or full comparison was performed.
