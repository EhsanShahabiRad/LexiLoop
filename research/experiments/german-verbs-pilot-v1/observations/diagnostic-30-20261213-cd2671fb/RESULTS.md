# 30-request diagnostic results — 2026-12-13

The observed context-limit failures disappeared in this small diagnostic. This is not an all-pass run: one Hybrid result is pending review. Cold Hybrid latency did not improve. The full second thesis experiment was not executed.

## Scope and safeguards

- Stage A: six Hybrid requests: independent empty databases for können and kann, each followed by two cached repeats. The canary passed before Stage B began.
- Stage B: 24 cold requests: lernen, schläfst, können and kann × DB-only, Direct LLM and Hybrid × two repetitions. Each trial used its own empty database.
- Authorization: total USD 1, split USD 0.40/0.60, approved at 2026-12-13T12:20:05.2232073Z, expires at 2026-12-13T13:20:05.2232073Z. These are completed, consumed runs; archived records do not authorize a new paid execution. Planning files remain non-authorizing.
- Only 127.0.0.1:55480 / lexiloop_test was used; 26 fresh disposable databases were retained. The test server started for this task was stopped afterward. The application database was not used.
- Frozen source, first-run observations, selected reference facts and model profiles were preserved. All 572 frozen files matched after execution. No commit, push, ZIP or file hashes.

## Stage A: canary

| Metric | Result |
| --- | ---: |
| Clean executions with lexical payload | 6/6 |
| Cached repeats | 4/4 |
| Owner, surface mapping and selected concept checks | 6/6 each |
| Failures / unknown billing | 0 / 0 |
| Core verifier input counts | 2670, 2421 |
| Known calculated cost | USD 0.0837576 |
| Engine wall time | 127.822 s |

Cold requests took 50.905 and 39.753 seconds. Cached repeats took 1.268–1.751 seconds. The mixed cold/cache median must not be presented as cold latency.

The matched first-run repeated-query slice had 18 requests (three repetitions), six clean payloads, 12 context_limit failures and four cache hits. The new canary has one repetition and six requests. These correlated, unequal-size observations are descriptive, not an independent statistical estimate.

## Stage B: matched cold comparison

Old figures below use only the same four cases and cold scenario: 12 requests per arm, three repetitions. New figures use eight requests per arm, two repetitions. They do not compare this small run to the entire 756-request first experiment.

| Arm | Old clean executions | New clean executions | Old/new lexical payloads | Old/new selected-concept coverage | Old/new clean median |
| --- | --- | --- | --- | --- | --- |
| DB-only | 12/12 | 8/8 | 0/0 | 0/15 → 0/10 | 0.190 → 0.194 s |
| Direct LLM | 12/12 | 8/8 | 12/8 | 15/15 → 10/10 | 9.247 → 9.897 s |
| Hybrid | 9/12 | 7/8 | 9/8 | 12/15 → 10/10 | 39.646 → 42.149 s |

DB-only clean executions are correct empty misses, not lexical answers. Hybrid returned canonical data in all eight requests, including the pending-review result; only seven meet the original clean-execution definition. The analysis retains approved facts from the partial result rather than treating those facts as missing.

- Hybrid clean execution rate: 75% → 87.5%.
- Hybrid context_limit failures: 3 → 0. Unknown billing: zero in both matched slices.
- Hybrid maximum core verifier input count: 4841 → 3107. Candidate content varies stochastically, so this is not an identical-payload causal token benchmark.
- Hybrid cost per recorded request: USD 0.03873736 → 0.04057653 (about 4.75% higher).
- Hybrid cost per clean lexical payload: USD 0.05164981 → 0.04637317 (about 10.2% lower).
- Hybrid clean cold median: about 6.3% slower. More requests now reach usable results, so latency is conditioned on a different successful subset; retain the failure counts alongside it.
- Comparison CLI exit code: 1; exported failure: incomplete_trial. All 24 requested samples were recorded. This must not be relabeled as an all-pass export.

## Pending-review result

The second Hybrid repetition for schläfst returned resolved canonical owner schlafen and a persisted inflected-form link. Independent mapping verification passed. Core verification was partial:

| Reference | Verdict | Reason |
| --- | --- | --- |
| sense_numbness | review | insufficient_evidence |
| quality_translation_definition_6 | reject | translation_mismatch |

Approved translations were retained; the affected definition remained null. No quality gate was bypassed. The review references alone do not establish which linguistic judgment is correct; independent adjudication is still needed. This is a quality-review outcome with available canonical data, not a transport failure or data loss. Only bounded verdict references and reason codes are archived in review-verdicts.json; private summaries and full stored contexts are excluded.

## Cost and physical calls

| Stage | Application requests | Physical provider calls | Count / generation calls | Known calculated USD |
| --- | ---: | ---: | ---: | ---: |
| Canary | 6 | 16 | 8 / 8 | 0.0837576 |
| Comparison | 24 | 80 | 40 / 40 | 0.3890762 |
| Total | 30 | 96 | 48 / 48 | 0.4728338 |

There were 29 clean executions, of which eight were expected empty DB-only misses; 22 responses contained lexical payloads, 21 of them clean. Generation usage totals: 82,027 input tokens and 33,815 output tokens. Unknown-cost generations: zero. Cost uses recorded usage and unchanged configured profile prices; it is not an invoice reconciliation. No pricing update or claim about current public prices was made.

Combined engine wall time was 653.283 seconds (about 10 minutes 53 seconds), excluding setup, build, analysis and pauses. The comparison stage took 525.461 seconds.

## Database and repository verification

All 26 disposable databases passed read-only postflight checks: 13 migrations; 31 public application tables excluding migration history; 408 application columns; 84 foreign keys; 94 non-primary indexes; 85 check constraints; zero users, user_meanings and collection_items. See postflight-verification.csv.

The evaluation CLI build passed with zero errors and three existing NU1902/NU1903 package-vulnerability warnings. The frozen implementation verified successfully after the archive was added. No application source, frontend, migration, canonical document, reference or existing observation file was edited in this task.

## Reproduction and evidence

- [Canary JSON](canary/run.json) and [summary CSV](canary/summary.csv)
- [Comparison JSON](comparison/run.json) and [summary CSV](comparison/summary.csv)
- [Matched analysis](diagnostic-analysis.json), [analysis script](analyze-diagnostics.mjs)
- [Postflight](postflight-verification.csv), [review verdicts](review-verdicts.json), [execution record](execution-metadata.json)
- Each stage also exports samples.csv, calls.csv and quality.csv. All raw exports were copied byte-for-byte, without calculating hashes.

To recompute analysis from the repository root without any database or provider calls, use the command below. Its last argument must be a new path; the script refuses overwrite.

```powershell
node .\research\experiments\german-verbs-pilot-v1\observations\diagnostic-30-20261213-cd2671fb\analyze-diagnostics.mjs .\research\experiments\german-verbs-pilot-v1\observations\corrected-comparison\run.json .\research\experiments\german-verbs-pilot-v1\observations\diagnostic-30-20261213-cd2671fb\canary\run.json .\research\experiments\german-verbs-pilot-v1\observations\diagnostic-30-20261213-cd2671fb\comparison\run.json .\research\experiments\german-verbs-pilot-v1\observations\diagnostic-30-20261213-cd2671fb\rubric.json $env:TEMP\lexiloop-mini30-reanalysis-new.json
```

## Interpretation and next step

The diagnostic supports improved reliability for the observed context-limit cases and preserved selected-concept coverage. It does not show faster cold responses, exhaustive lexical completeness or general linguistic accuracy. These cases were already observed in the first experiment, the sample is small, repetitions differ, cached canary observations are correlated, and definitions/additional glosses remain unadjudicated. No concurrent, reverse-English, complete morphology, details-enrichment or full-plan evaluation was performed here.

Inspect the pending-review outcome before selecting any further targeted fix. Keep this archive as a diagnostic, not the full second thesis result. A future complete run needs a fresh finite run authorization and a declared analysis protocol; no further paid calls were made by this task.
