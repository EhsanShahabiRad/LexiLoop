# Discussion

# Final results

| architecture | n | available | strict | conservative | commonNumerator | commonDenominator | secondaryNumerator | secondaryDenominator | medianMs | p95Ms | inputTokens | outputTokens | knownUsd | unknownReservedUsd | costPerObservation | source | scope | limitation |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| db_only | 78 | 0 | not estimable | not estimable | 0 | 208 | 0 | 110 | 208.5486 | 234.7044 | 0 | 0 | 0 | 0 | 0 | research/experiments/german-verbs-translation-only-v1/with-verifier/historical-summary.json | 78matchedhistoricalcoldcells,measured | Not equivalent functionality;missing2historicalcoordinates remain explicit |
| direct_llm | 78 | 77 | 0.9834710743801653 | 0.9694501018329938 | 196 | 208 | 38 | 110 | 10241.833849999999 | 16896.8962 | 39198 | 62779 | 0.7061859999999996 | 0.043525 | 0.009053666666666663 | research/experiments/german-verbs-translation-only-v1/with-verifier/historical-summary.json | 78matchedhistoricalcoldcells,measured | Not equivalent functionality;missing2historicalcoordinates remain explicit |
| hybrid | 78 | 76 | 0.9915682967959528 | 0.9686985172981878 | 192 | 208 | 55 | 110 | 35767.1783 | 83314.3178 | 659902 | 193345 | 3.0253053000000008 | 0 | 0.038785965384615394 | research/experiments/german-verbs-translation-only-v1/with-verifier/historical-summary.json | 78matchedhistoricalcoldcells,measured | Not equivalent functionality;missing2historicalcoordinates remain explicit |
| translation_without_verifier | 80 | 80 | 0.9427753934191703 | 0.8258145363408521 | 161 | 212 | 18 | 112 | 3781.925300000001 | 20936.526650000003 | 7000 | 6483 | 0.07882999999999998 | 0 | 0.0009853749999999997 | research/experiments/german-verbs-translation-only-v1/with-verifier/historical-summary.json | all80flat-list,reconstructed | Not equivalent functionality;missing2historicalcoordinates remain explicit |
| translation_with_verifier | 80 | 75 | 0.9957805907172996 | 0.9936842105263158 | 127 | 212 | 13 | 112 | 11800.00174999999 | 30410.446750000025 | 38557 | 38788 | 0.4649939999999999 | 0 | 0.005812424999999999 | research/experiments/german-verbs-translation-only-v1/with-verifier/historical-summary.json | all80flat-list,reconstructed | Not equivalent functionality;missing2historicalcoordinates remain explicit |

Primary paired result: strict659/699to472/474;conservative659/798to472/475. Correct retention472/659,186review,1reject. Common161/212to127/212;secondary18/112to13/112.80verificationsets,75nonempty,5validempty,0failure. NewUSD0.386164;combinedUSD0.464994. Median reconstructed3.781925to11.800002seconds. No independently incorrect candidates.

Totals and inclusion rules: consolidated-results.json;financial-summary.json. No pooled universal ranking.

Verification improves conditional purity but removes187correctoccurrences and39confirmedconceptoccurrences. Its additional cost/time do not establish greater overall usefulness. Test04B is paired filtering of A,not another80generation samples. Earlier optimized settings and before/after runs are time-confounded and exploratory. See original Test02andTest03quality judgments for rich-entry lexical/definition assessment.
