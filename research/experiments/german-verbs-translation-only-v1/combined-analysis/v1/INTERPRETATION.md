# Test 04B: interpretation of the paired findings

## Controlled result

The frozen verifier increased conditional strict correctness from 659/699 (94.2775%) to 472/474 (99.5781%), a gain of 5.3005 percentage points. Conservative correctness increased from 659/798 (82.5815%) to 472/475 (99.3684%), a gain of 16.7870 points. These rates describe the selected pass-only output, not retention of all valid information.

The filter retained 472/659 independently classified correct occurrences (71.6237%), withheld 186 (28.2246%) for review and rejected one (0.1517%). No correct candidate was unavailable. Thus 187 correct occurrences were removed from the usable view. The experiment demonstrates a measurable increase in selected-list purity together with substantial valid-information loss; it does not demonstrate a net improvement under an independently specified utility function, because no such threshold was predefined.

| Original independent class | Pass | Review | Reject | Unavailable | Total |
|---|---:|---:|---:|---:|---:|
| correct | 472 | 186 | 1 | 0 | 659 |
| partially_correct | 2 | 36 | 2 | 0 | 40 |
| incorrect | 0 | 0 | 0 | 0 | 0 |
| unsupported | 0 | 0 | 0 | 0 | 0 |
| ambiguous_context_dependent | 1 | 91 | 7 | 0 | 99 |
| not_assessable | 0 | 0 | 0 | 0 | 0 |

There were 313 review decisions and 10 rejects. Review is an abstention and pending evidence, not proof of error. The original source-based agent-assisted judgments with partial masking remain unchanged and are not human-expert gold. The single correct-class rejection, T04A-064:C0010 (vorbeikommen, exact candidate “to get around”), already had a manual-review flag in the independent assessment; this uncertainty is preserved rather than resolved in favor of either the verifier or the original judgment. All 131 original manual-review bindings remain unresolved as originally recorded.

## Restricted and incomplete translations

Only 2/40 partially correct candidates and 1/99 context-dependent candidates were retained. Of the latter, 91/99 (91.9192%) were withheld for review and 7 rejected. The verifier therefore mostly excluded the uncertain/restricted content under its frozen bare-verb policy. It also withheld many independently correct items. Partial/context-dependent candidates must not be relabeled as independently incorrect to manufacture negative cases.

The original workload contains zero independently established incorrect, unsupported or not-assessable candidates. Specificity, false-positive rate, independent error-detection rate and cost per incorrect translation removed are not estimable. A positive-only precision value or absence of known incorrect accepted strings does not establish verifier error-detection performance.

## Availability, coverage and consistency

All 80 observations produced complete valid decision sets, with 160 physical attempts: 80 counts and 80 verifications. No operation failed, remained unstarted, had unknown billing or was automatically retried. There were 75 nonempty lists and five valid empty lists, reducing usable-list availability from 80/80 to 75/80 (93.75%). The empty results were T04A-032/T04A-071 for erkundigen and T04A-034/T04A-073/T04A-074 for vergewissern. This is an observed reflexive-verb concentration. The contract returns verdicts without explanations, so the exact reason for each abstention cannot be established from the response alone.

Confirmed common coverage fell from 161/212 (75.9434%) to 127/212 (59.9057%), losing 34 confirmed concept occurrences and 16.0377 percentage points. Secondary coverage fell from 18/112 (16.0714%) to 13/112 (11.6071%), losing five and 4.4643 points. The all-80 denominators remain fixed; possible links receive no credit. No filtered concept set exceeds the original set. All four valid additional translation occurrences were retained. Loss attributed to review/reject can overlap and is not added as disjoint categories.

Of 325 exact bindings, 221 occurred at least twice and had at least two available decisions. 188/221 (85.0679%) were consistent and 33/221 (14.9321%) disagreed across observations. The other 104 bindings are singletons and excluded from consistency rates. Full pass/review/reject distributions remain available without a majority or priority collapse. Repeated observations of the same words are correlated, not 80 independent generation samples.

## Financial and performance trade-off

New verifier expenditure was USD 0.3861640, or USD 0.00482705 per original observation, with zero unknown exposure. Historical generation expenditure remains USD 0.0788300; combined known expenditure is USD 0.4649940. The combined cost is 5.8987 times the original generation cost, a 489.8693% increase; verification contributes 83.0471% of the combined amount. Known configured-rate expenditure is not an independently reconciled invoice. New input/output tokens were 31,557/32,305, with 13,442 reasoning tokens already inside output and zero cached input.

Actual additional verification-stage median/P95 were 7.427976/12.329678 seconds. Reconstructed without-verifier median/P95 were 3.781925/20.936527 seconds; reconstructed with-verifier values were 11.800002/30.410447 seconds. The median estimated combined latency is 3.1201 times the original estimate. Combined statistics were computed from individual observation sums, not by adding medians or percentiles. These are sequential reconstructions using the unchanged 14.36975 ms warmed database proxy, not measured application end-to-end performance.

The measured additional stage includes preparation, counting, rate admission, provider response, parse and binding/filtering, with archival excluded consistently with Test 04A. Local post-limiter admission across 160 calls had median 0.018 ms and P95 0.0874 ms; it provides no evidence of a material admission delay in this run and is not a wire timestamp. The original run header-to-finish wall duration was 715.896 seconds; summed measured verification stages were 625.173676 seconds. Their 90.722324-second residual includes excluded archival, scheduling and other bookkeeping, not isolated filesystem time. Per-observation archival-only overhead was not separately persisted. Inner-handler timing includes client/network/provider effects and cannot isolate model inference.

This workload supports a specific trade-off: higher conditional purity, lower usable-list availability, lower common/secondary coverage and substantial additional time and cost. It does not show that the overhead and information loss are universally justified. No product gate, prompt or policy was changed based on these results.

## Supplementary historical context

Historical DB-only, Direct LLM and Full Hybrid have 78 matching recorded coordinates and two missing coordinates each. Missing outcomes remain in the 400-row five-architecture export. Historical DB-only returned no translations on the selected cold/empty cells, so its approximately 0.209-second median is not an equivalent successful dictionary service. Historical Direct LLM and Hybrid median/P95 measured application latencies were 10.241834/16.896896 and 35.767178/83.314318 seconds. Their known costs over the 78 recorded cells were USD 0.7061860 and USD 3.0253053; Direct LLM also retains historical unknown exposure USD 0.0435250.

Those systems generated richer structured entries, and Hybrid included resolution, verification and conditional persistence. Their contextual historical linguistic judgments were not regraded under the flat-string rubric. Primary A/B results use all 80 original coordinates; the historical export also gives matching per-coordinate A/B timing and missingness. Figure 14 uses 78 recorded matched coordinates and discloses N=78. Its A/B P95 values therefore differ from the all-80 primary P95 values. Do not mix those denominators or attribute all historical differences to the verifier alone.

The full comparison, including output availability, lexical quality, concepts, provider attempts, tokens, known/unknown costs and persistence responsibilities, is in historical-comparison.csv and historical-summary.json. It is descriptive, not a controlled causal comparison or a claim of equivalent functionality.

## Reproduction and stopping

All original Test 04A outputs, frozen judgments and historical evidence are preserved. Primary analysis and 14 SVG/PNG pairs reproduce byte for byte with no provider or database access and no file digests. The complete mandatory report contains all created source/evidence/figure bytes and actual verification results. No additional paid experiment, product implementation, database operation, commit or push follows Test 04B.
