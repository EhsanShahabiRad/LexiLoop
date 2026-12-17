# Test04A scientific interpretation

## Completed execution

All 80 planned observations were initialized and completed between 2026-12-15T11:29:34.2940051Z and 2026-12-15T11:37:21.5731423Z. All 80 returned completed, nonempty, structurally valid JSON string arrays. There were 80 input-token-counting attempts and 80 translation-generation attempts: 160 physical attempts, no mapping and no verifier. There were no failed, unavailable, unknown-billing or unstarted Test04A observations. These zero counts are retained in the reconciliation rather than silently omitted categories.

The finite USD5 authorization activated at 2026-12-15T11:29:02.179Z and expired at 2026-12-15T15:29:02.179Z. Execution used USD0.0788300 known calculated expenditure and USD0 unknown reservation. It ended normally well within the window. No failed operation was retried and no subsequent paid operation is authorized by the unused balance. The one-shot execution lease was consumed. Test04B was not executed.

Original request bodies, dispatch records, response bytes, accounting, initialized/completed checkpoints and budget journal are retained in [the original run](observations/f4429e95-3eb5-4ca5-9734-306a94cd6810/run.json). Credentials and request headers are not recorded. No product implementation or database changes were made.

## Raw linguistic candidates versus usable lists

Raw output contains 798 string occurrences and 325 distinct exact infinitive/original-string bindings. Every binding was independently assessed against the 40 consulted source records in [assessment/sources.json](assessment/sources.json). These are source-based, agent-assisted judgments with partial masking, not human-expert gold or a second model verdict. The reviewer knew the frozen reference inventory. Shared lexical decisions are explicit in [review-decisions.json](assessment/review-decisions.json); initial English 'to' is matched only to apply the same lexical judgment. Original strings, candidate IDs and distinct-binding counts are never merged.

A usable list means completed output passing the frozen structural checks. It does not mean every string is linguistically correct, context-free, suitable for canonical storage, or complete. Raw and usable scopes are exported separately. They have identical numerical results here because all 80 lists pass structural validation. This equality is an observed outcome, not a rule that discards invalid raw candidates.

| Scope and weighting | Correct | Partial | Incorrect | Unsupported | Context dependent | Not assessable | Strict correctness | Partial inclusive | Conservative all-class correctness |
|---|---:|---:|---:|---:|---:|---:|---|---|---|
| Raw, occurrence | 659 | 40 | 0 | 0 | 99 | 0 | 659/699 = 94.28% | 699/699 = 100% | 659/798 = 82.58% |
| Usable lists, occurrence | 659 | 40 | 0 | 0 | 99 | 0 | 659/699 = 94.28% | 699/699 = 100% | 659/798 = 82.58% |
| Raw, distinct binding | 259 | 20 | 0 | 0 | 46 | 0 | 259/279 = 92.83% | 279/279 = 100% | 259/325 = 79.69% |
| Usable lists, distinct binding | 259 | 20 | 0 | 0 | 46 | 0 | 259/279 = 92.83% | 279/279 = 100% | 259/325 = 79.69% |

The strict/partial-inclusive denominator is correct + partial + incorrect. Thus 99/798 occurrence classifications (46/325 distinct) are excluded from those conditional rates and remain explicitly context dependent. The ambiguous occurrence rate is 99/798 = 12.41%. Incorrect and unsupported rates are respectively 0/798 and 0/798. Non-string elements are 0, so the conservative all-element denominator equals 798. No exact or normalized duplicates occurred: 0/798. No normalization transformations occurred. Repetition and synonym overlap are not exact duplicates and are not deleted.

The 100% partial-inclusive rate is conditional and is not evidence that every candidate is correct. Neither zero demonstrated incorrectness nor the high conditional strict rate proves an error-free producer. Partial translations and missing construction restrictions remain substantive limitations. The complete distributions, exclusions and candidate identities are available in [translation-review.csv](translation-review.csv), [quality-summary.csv](quality-summary.csv), [denominator-audit.json](denominator-audit.json), and [manual-review.csv](manual-review.csv).

## Coverage and linguistic review

The frozen reference remains 53 common and 28 selected secondary concepts, repeated four times per verb. Both raw and pipeline-usable coverage use all 80 recorded observations: 212 expected common occurrences and 112 expected secondary occurrences. Only unambiguous supported links count. Raw coverage is 161/212 = 75.94% common and 18/112 = 16.07% secondary; usable-list coverage is independently the same 161/212 and 18/112. No failed-list candidate is silently credited as pipeline-usable. The conditional usable-only subset is exported as a separate diagnostic and happens to coincide here.

Possible links receive no credit. For example, 'should' can be a defensible translation of sollen without establishing whether the intended construction is advice, obligation or a condition. 'strike' under streichen does not determine deletion, nautical lowering or geological orientation. 'lift' under aufheben cannot by itself distinguish pickup from raising a body part. These ambiguities are not filled with a historical definition. Missing coverage therefore combines actual omissions with semantic associations that cannot be established from a flat string. It is a lower bound, not a claim that the uncredited concepts are necessarily absent.

There are 131 distinct bindings requiring manual follow-up: all 20 partial, all 46 context-dependent, and 65 otherwise correct bindings with disputed/unresolved concept links. Manual-review flags are retained even where the lexicographic translation itself is correct. The exact reflexive-entry convention for erkundigen and vergewissern comes from the fixed inventory;no artificial non-reflexive meaning is introduced. Other optional reflexive and construction-specific readings remain marked when English strings omit essential context.

The philosophical aufheben/sublate binding is supported by a published translator note and occurs in 4 observations. It is reported as an additional attested translation without increasing the 53/28 reference denominators. No list is sent for canonical persistence.

All 325 judgments were frozen in [linguistic-judgments.freeze.json](linguistic-judgments.freeze.json) before final analysis and before any possible Test04B execution. Test04B must never receive this assessment evidence.

## Actual measurements and combined estimate

The completed calibration is reused byte-for-byte;it was not repeated and the application database was not accessed again. Its fixed successful-measurement median is 14.36975ms. The selected existing gehen/geht full retrieval path had 100/100 successful measured attempts,plus 10 warmups. It is a warmed single-verb retrieval proxy,not a retrieval measurement for the 20 experimental verbs.

| Metric, all 80 observations | Mean (s) | Median (s) | P95 (s) | Minimum (s) | Maximum (s) | Sample SD (s) |
|---|---:|---:|---:|---:|---:|---:|
| Actual generation stage | 5.734027 | 3.767556 | 20.922157 | 1.163830 | 36.647423 | 6.667826 |
| Estimated DB + generation | 5.748397 | 3.781925 | 20.936527 | 1.178200 | 36.661793 | 6.667826 |

The actual stage includes preparation,input counting,rate admission,generation,parsing and structural validation. Raw/checkpoint archival is subtracted;budget journal IO stays inside. The existing 20 physical attempts/minute limiter affects the count/generation sequence. Tail latency includes waiting for admission;it is not isolated model inference time. The dispatch.json timestamp is written before entering the inner rate handler,so it marks queued pipeline submission,not an independently instrumented network-send instant. Its rolling-window maximum of21 submissions cannot validate or disprove the actual20-admission/minute gate. The frozen handler enqueues admission only when fewer than20 admissions remain in its previous-minute queue. No wire-level admission timestamp was recorded;this observational limit is retained. The median count-attempt timer is 533.3481ms and generation-attempt timer 1864.2051ms;each includes its own admission boundary. Their separate medians must not be added as if they were a stage median.

EstimatedCombined(i) = 14.36975ms + measuredGenerationStage(i). Each individual sum is summarized;aggregate percentiles are never added. The estimated median is 3781.9253ms and P95 is 20936.52665ms. Alternative DB-mean and DB-P95 assumptions produce estimated medians 3782.630905ms and 3785.06685ms. These sensitivity calculations add no new DB observation. Structural validation median is 0.0463ms,P95 0.1398ms. No actual application end-to-end,first-token,query mapping or grammar-preservation performance for the 20 verbs is measured.

## Token and financial accounting

The 80 generations used 7000 input and 6483 output tokens. Output already includes 2313 reasoning tokens;these are not charged twice. Implicit cached input is 0. Average input is 87.5 tokens and output 81.0375 tokens per observation. Median output is 44;P95 is 250. Count calls have zero configured price but are 80 separate physical attempts and consume time/rate admission.

At frozen rates of USD2/million uncached input and USD10/million output,the independent sum is 7000*2/1000000 + 6483*10/1000000 = USD0.07883. The mean is USD0.000985375 per observation,median USD0.000616 and P95 USD0.002674. Maximum individual known cost is USD0.003414. This is configured usage accounting,not a provider invoice. Unknown financial exposure is explicitly zero in this run. The USD5 ceiling and four-hour expiry were preserved.

## Historical descriptive comparison

Each prior architecture supplies 78 recorded matched empty-state/cold cells,with 2 original unavailable cells retained. The Test04A matched subset is the same 78 coordinates for each architecture;its known total is USD0.077738,or USD0.0009966 per observation. Its actual stage median is 3.767556s,P95 22.938415s;estimated combined median is 3.781925s,P95 22.952785s. Its input/output totals are 6824/6409.

| Architecture | Recorded/missing | Known USD/observation | Input tokens/observation | Output tokens/observation | Actual median (s) | Actual P95 (s) | Physical attempts | Translation available |
|---|---|---:|---:|---:|---:|---:|---:|---|
| Test04A matched producer | 78; 2 historical-coordinate exclusions | $0.0009966 | 87.49 | 82.17 | 3.768 | 22.938 | 156 | 78/78 |
| direct_llm | 78; 2 unavailable cells | $0.0090537 | 502.54 | 804.86 | 10.242 | 16.897 | 156 | 77/78 |
| hybrid | 78; 2 unavailable cells | $0.0387860 | 8460.28 | 2478.78 | 35.767 | 83.314 | 649 | 76/78 |

Matched known mean cost is approximately 88.99% lower than historical Direct LLM and 97.43% lower than historical Hybrid. These are descriptive known-cost differences,not total invoice savings. Direct retains USD0.043525 unknown historical reservation;it is not silently treated as known zero cost. Test04A has lower median latency than both,but its matched P95 is higher than Direct LLM's16.8968962s. It is therefore inaccurate to claim uniformly faster tail performance.

Original contextual assessment scores are: Direct strict476/484,7 excluded of491 returned binding occurrences;Hybrid strict588/593,14 excluded of607. Direct common coverage196/208,secondary38/110;Hybrid192/208 and55/110. These are original rich-entry judgments,not regraded isolated strings. Their better contextual identifiability means the scores are not directly interchangeable with Test04A's flat-string lower bounds. The two missing cells do not receive invented outcomes. Historical logged-attempt totals lack the newer per-attempt dispatched flag;they are retained as originally logged,whereas Test04A dispatch is independently evidenced. Token means divide known reported totals by all78 recorded observations;unknown usage is not measured and must not be interpreted as genuine zero consumption. Historical per-cell IDs,failures,unknown exposure,availability,all class counts and coverage are retained in [historical-comparison.csv](historical-comparison.csv) and [historical-summary.json](historical-summary.json).

Direct produces a richer structured dictionary entry;Hybrid also resolves identity,verifies content and may persist/re-read it. Test04A assumes canonical resolution and grammar retrieval,omits definitions,forms and online verification,and returns a flat list. Differences cannot be attributed solely to verifier removal and do not establish functional equivalence or causal superiority.

## Figures, reproducibility and stopping

Seven figures are available as editable Vega specifications,SVG and PNG under [figures](figures/inventory.json). Raw/usable scope series are displayed side by side and must not be summed. Whiskers represent P95,not confidence intervals. Figures04/07 distinguish actual stage from estimated combined latency.

Offline analysis and every SVG/PNG/spec reproduce byte-for-byte:41 derived artifacts checked,without hashes,provider calls or database access. A separate malformed-list synthetic regression verifies raw versus usable denominators with a non-string element;its data remain private and are not scientific observations. Source freeze still matches all528 measurement inputs. See [README.md](README.md) for reproduction. Product/database and historical preservation are checked separately in the mandatory report.

Stop after Test04A. There are no remaining Test04A paid observations. Do not retry or rerun it. Test04B requires separate explicit authorization and must use the exact retained original candidates under its already frozen contract.
