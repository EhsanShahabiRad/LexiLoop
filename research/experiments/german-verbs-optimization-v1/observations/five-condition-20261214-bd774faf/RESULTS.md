# Five independent Hybrid optimization conditions — observed results

Completed 2026-12-14 (Europe/Berlin). **150 measured requests, USD 4.4853314 total**, below the approved USD 10 ceiling and original four-hour expiry. The sequence ran from 00:51:09 to 02:50:15 local time (23:51:09Z–01:50:15Z). Every request used a newly created empty database on the approved disposable PostgreSQL cluster; no application database or default configuration changed. These are exploratory measurements, not the full second thesis experiment or linguistic certification.

| Condition (30 requests each) | Known USD | All-request p50 (s) | Clean p50 (s) | Clean / 30 | Translations | Published / pending definitions | Selected concepts |
|---|---:|---:|---:|---:|---:|---:|---:|
| A — Preserved standard | 1.1081269 | 38.94 | 39.33 | 27/30 | 198 | 190 / 8 | 38/40 |
| B — Concise output | 1.0989745 | 35.94 | 35.87 | 27/30 | 237 | 207 / 30 | 39/40 |
| C — Low generation reasoning | 0.9354785 | 32.09 | 30.36 | 26/30 | 160 | 158 / 2 | 40/40 |
| D — Luna generation | 0.4316550 | 29.28 | 23.73 | 17/30 | 109 | 104 / 5 | 40/40 |
| E — Explicit prefix cache | 0.9110965 | 40.96 | 40.99 | 29/30 | 193 | 169 / 24 | 39/40 |

Clean means a resolved payload with no sample/trial failure. It does **not** mean all meanings are present or every definition is approved. Pending is the number of returned translations without a published individual definition. Fully defined returned responses were A22, B16, C28, D27 and E18, including some responses with other quality flags; this is not a completeness or success certificate. All-request latency retains failures. Clean p50 conditions on success. Quantiles here use linear interpolation at (n−1)p; original runner CSVs use nearest-rank percentiles and remain unchanged (for example C's original clean p50 is 30.3285s versus 30.3589s here).

## What the measurements support

- **B, concise:** all-request cost decreased 0.83%; clean p50 decreased 8.79%. Across the same 25 clean case/repetition pairs, cost decreased 6.69% and paired median latency decreased 4.61s. It returned more translations (237 versus 198), but held 30 definitions versus 8. This does not establish a quality-preserving improvement.
- **C, low reasoning:** total cost decreased 15.58% and clean p50 decreased 22.80%. On 24 matched clean pairs, cost decreased 22.63% and paired median latency decreased 8.35s. Selected-concept coverage was 40/40, but only 160 translations were published versus 198 under A. Fewer extras or senses cannot be counted as an efficiency gain without independent review of their meaning inventories.
- **D, cheaper generation:** total cost decreased 61.05% and clean p50 decreased 39.65%, but only 17/30 requests were clean and only 109 translations were published. It required 126 paid generations versus A112, including additional continuation work. The unchanged verifier exposed invalid candidates and pending review. This model is not a supported default replacement on this evidence.
- **E, caching:** total cost decreased 17.78%, with 29/30 clean requests. Clean p50 increased 4.23%; there is no speed improvement in this sample. Its 26 matched clean pairs cost 23.95% less, with a paired median latency increase of 0.32s. It returned 193 translations with 24 pending definitions. Caching is promising for input cost, but these data do not establish unchanged semantic quality.

No application default was promoted from this comparison. The production working copy already used concise prompts before this task; A reconstructs the earlier standard exactly from the preserved source freeze. B uses those pre-existing current concise instructions. C/D/E each change only their declared intervention against A, not cumulative optimizations. Mapping stays Luna/none and every verifier stays Sol/medium.

## Actual cache accounting

E recorded **108,220 cache-read tokens**, **9,180 30-minute cache-write tokens**, and 110,053 ordinary input tokens; their sum is 227,453 input tokens. Of 119 generation calls, 56 carried reads and four carried writes. Writes and reads both count in USD 0.9110965; no extra paid warmup or padding was used. The exact same observed E input/output usage at pinned uncached rates would cost USD 1.1121245: an arithmetic net cache saving of **USD 0.2010280**, including write premiums. This accounting counterfactual does not predict uncached answers, latency or quality. PostgreSQL cache hits were zero in every condition because all trial databases began empty.

Reasoning tokens remain included in output billing. Cache costs and receipts were validated and atomically persisted with the attempt, then reread from PostgreSQL; ordinary/input-read/input-write classes and profile prices reconcile exactly.

## Retained failures and integrity checks

All 150 planned samples are retained: 126 clean and 24 flagged. There were 1,196 physical provider attempts: 600 input counts and **596 settled paid generations**, with **zero unknown paid generations**. Three unbilled input-count failures (two A, one E) left the individual operation inactive; their zero-cost/count-only nature is retained in postflight. No uncertain paid generation was replayed. A preliminary restricted-network attempt had ten additional unbilled count attempts and zero generation attempts; it is separately archived and excluded from the measured 150.

A: two allocation_inactive and one pending_review. B: two pending_review and one context_limit. C: four pending_review. D: six invalid_candidate and seven pending_review. E: one allocation_inactive. Resolved-with-review payloads remain useful partial data, not clean completion. Some definitions or senses were held by the unchanged independent quality policy. No accepted definition was fabricated or weakened to improve timing.

The read-only postflight reconciled all 150 databases and 1,196 dispatched attempt rows against JSON exports; token counts, states and known charges agree. No users, user meanings, collections or collection items were created. Existing migrations were applied only to these new test databases; all recorded snapshots are empty and reproducible. The task-started test server was stopped after postflight; databases remain retained for inspection.

## Scientific limits

Six previously observed simple headword/form cases, five repetitions each, sequential A→E order: time, load, stochastic output and cache warmth are confounded. These results are descriptive. The frozen selected-concept rubric is unchanged and covers selected common concepts, not every valid German meaning. Inventories differ substantially; no condition proves complete semantic preservation. Definitions have not received an independent exhaustive semantic adjudication.

Unchanged raw closed-reference precision treats unlisted extra glosses as unmatched, not proven linguistic errors. The full grammatical-slot reference exceeds the lazy core projection: a verified query-surface link is exported as an inflected form with limited metadata, and no eager grammar request was added. Raw slot scores therefore are not evidence of complete morphology quality or its absence. Original scores and denominators remain intact; do not retune the reference from these outputs.

## Reproduction and artifacts

[Protocol](PROTOCOL.md), [fixed plan](plan.json), [pinned conditions/prices](conditions.json), [unchanged concept rubric](reference-rubric.json), [analysis JSON](analysis.json), [summary CSV](summary.csv), [all-request CSV](requests.csv), [database postflight](postflight.json), [sequence summary](sequence-summary.json), and each condition's complete run/summary/samples/calls/quality files are retained here. Operational grants and credentials are excluded; none of these artifacts authorizes another paid run.

Offline analysis from the repository root (choose a new output directory):

```powershell
node .\research\experiments\german-verbs-optimization-v1\analyze.mjs .\research\experiments\german-verbs-optimization-v1\observations\five-condition-20261214-bd774faf <new-output-directory>
```

The source scripts validate the fixed plan, actual role profiles and token prices before analysis. The mandatory task report provides complete source before/after content, automated verification and preservation audit. Further work should focus on independent inventory/definition review, count-failure diagnostics and quality defects before a broader or full second thesis run, with its own current approval.
