# Test 03 — Extended unseen German verb evaluation

Status: completed evidence assessment of an interrupted experiment, 15 December 2026 (Europe/Berlin). This is not a completed 384-request scientific run. Source-based agent assessment is not human-expert gold. No further paid benchmark is started by these artifacts.

## Execution and missingness

The frozen design contains 20 eligible lemmas, 40 lemma/form queries, three architectures, two repetitions, 240 empty-state slots and 144 additional matched-state slots. Study B reuses the relevant Study A empty observations. The primary reference remains 53 common and 28 selected secondary concepts; additional valid readings are separately versioned and never enlarge those denominators after output.

The first attempt initialized slots 1–14 but lost its in-memory application samples after TLS failure and termination. Seven token-count attempts and database/wire evidence remain; no generation was dispatched. Its original framework run ID and application outcomes are unavailable and are not reconstructed. The separately authorized continuation has actual run ID `8099046c-daa7-47d4-92b9-77b5cb3aeebd`, ran from 2026-12-14T23:23:17.4851777Z to 2026-12-15T00:02:50.2618849Z, and preserves original orders 15–384.

Of its 370 exported trial rows, **205 are actual initialized executions and 165 are unstarted allocation-stop placeholders**. At order 137, Direct generation failed with `HttpRequestException`, no HTTP response/status or usage receipt. USD 0.043525 remained reserved with unknown billing. The finite research allocation suspended subsequent paid trials. DB-only continued because it performs no provider request. This was not USD 10 exhaustion. No failed/unknown call was retried. The full planned reconciliation is 205 available executions + 165 unstarted + 14 original outcomes unavailable = 384.

| Architecture | Executed / planned | Usable | Clean | Technical failures | Usable pending/partial | Known USD |
| --- | --- | --- | --- | --- | --- | --- |
| Database only | 123/128 | 45/123 | 123/123 | 0 | 0 | 0.0000000 |
| Direct LLM | 41/128 | 40/41 | 40/41 | 1 | 0 | 0.3822300 |
| Hybrid | 41/128 | 40/41 | 36/41 | 1 | 12 | 0.9415547 |

Expected DB-only empty misses are clean executions: 78 misses. Hybrid has one count-timeout/allocation_inactive failure and four usable pending-review results. Direct has one transport failure. Clean rates and usable rates use actual executed denominators; zero-latency unstarted rows are excluded. The initial 14 unavailable outcomes are neither fabricated failures nor successes.

The selected lexical N is 20, but paid observations reach only 15 focal lemmas, with partial first-repetition coverage and no complete second paid repetition. DB-only has broader coverage because it could continue after financial suspension. Overall arm percentages therefore have different vocabulary/state mixes and must not be interpreted as a balanced final ranking. The post-hoc complete-three-arm sensitivity subset contains 40 matched workload blocks per arm: Direct 40/40 usable; Hybrid 39/40 usable. Failures remain retained; selection bias remains.

## Linguistic assessment

All 829 active complete-content items were assessed: 40 identity associations, 155 form assertions, 514 translation/individual-definition bindings (including original withheld candidates), and 120 source-definition records. IDs are masked from arm/verdict/frequency in items.json, but the analyst prepared the reference and saw selected diagnostic examples. This is partial masking, not independent human blinding. 27 obsolete interim registry records remain inactive and are excluded from all metrics; active judgment values must exactly match their item values.

There are 637 returned translation occurrences and 486 globally unique published complete bindings. Every returned occurrence has its source definition available in the original Direct payload or supplementary uniquely matched canonical export (637/637). The original BenchmarkAnswer sourceDefinition projection is unchanged.

| Architecture | Translation correct / assessable | Excluded translation items | Definition correct / assessable | Published definitions / translations | Common concepts covered / expected |
| --- | --- | --- | --- | --- | --- |
| Database only | 123/131 (93.9%) | 0 | 100/108 (92.6%) | 108/131 | 131/362 |
| Direct LLM | 268/273 (98.2%) | 3 | 269/273 (98.5%) | 276/276 | 109/114 |
| Hybrid | 220/226 (97.3%) | 4 | 192/199 (96.5%) | 203/230 | 102/114 |

Strict correctness excludes unsupported, ambiguous and not-assessable content but retains partially correct content in its denominator. Partial-inclusive rates are separate in quality-summary.csv. No positively demonstrated incorrect translation or English definition was established in this selected sample; this does not establish error-free generation. There are partially correct and unresolved items. Globally unique published translation bindings: 471 correct, 8 partially correct, 2 unsupported and 5 context-dependent. Globally unique definition bindings: 446 correct, 8 partially correct, 2 unsupported, 5 context-dependent and 25 missing/not-assessable.

Examples with complete bindings in assessment/judgments.json:

- J000477: a controlled fixture uses repeal with an English definition covering any decision/restriction. The valid legal core remains, but this overextends the usual law/provision object; partially correct, not an AI-generated error attribution.
- J000302: sollen → be reportedly expresses the hearsay idea, but the bare English phrase is incomplete/restricted for arbitrary lexical verbs; translation partially correct.
- J000106/J000116/J000129: kneifen pain readings are attested, but dated/colloquial German restrictions are incompletely supplied.
- J000153/J000154/J000162/J000170/J000177: broad gleiten state transitions remain context-dependent; a sleep phrase does not establish unrestricted equivalence for every state.
- J000178 boat-specific plane and J000593 performance surpass remain unsupported by the consulted evidence, not demonstrated falsehoods.
- Water murmeln, figurative flüstern noise, philosophical aufheben, and explicit good-care construction have separately recorded supplemental support. Indexed excerpts are identified as excerpts; inaccessible full pages are not claimed as consulted.

The 50 missing English-definition occurrences comprise **19 confirmed withheld candidate definitions and 31 deliberately omitted fixture definitions**, with zero unexplained absences under this exact linkage method. This differs from incorrectly treating all missing definitions as failed generation. Source translations can remain usable while a definition set is pending.

All 40 identity associations and 155 asserted forms have defensible linguistic readings. This does not imply full internal representation conformity: six unique Direct identity associations use reflexive citation owners with sich rather than atomic headwords, and one uses a variant code differing from the frozen convention. These deviations are separately exported. Generic inflected aliases with null slots are valid associations with less metadata; participles and syncretic moods are not penalized for unrequested grammar. See morphologyAvailability in analysis.json for surface versus detailed finite-slot availability.

The partition audit finds no exactly repeated complete binding inside one sense. Twenty-five owner observations have overlap under the deliberately coarse reference concepts. Related fine distinctions (subject, construction, transitive/reciprocal use) are not automatically duplicate meanings. Exhaustive expert sense-partition equivalence is not established.

## Empty-state generalization and matched states

| Architecture | Available empty requests | Usable | Common coverage | Known USD | Median seconds |
| --- | --- | --- | --- | --- | --- |
| Database only | 78 | 0 | 0/208 | 0.0000000 | 0.209 |
| Direct LLM | 28 | 27 | 64/68 | 0.2458900 | 10.867 |
| Hybrid | 27 | 26 | 62/66 | 0.9415547 | 38.032 |

These available subsets do not cover the full planned 80 requests per architecture. No AI generalization conclusion is made for absent reflexive/polysemous categories or the second paid repetition. Category tables display actual lexical/request counts and NA where no observation exists.

For the balanced, post-hoc all-state subset V05/V08/V10 (two queries each, repetition 1, six requests per arm/state), common coverage is:

| State | DB only | Direct LLM | Hybrid |
| --- | --- | --- | --- |
| empty | 0/22 | 22/22 | 19/22 |
| preloaded | 22/22 | 22/22 | 22/22 |
| incomplete | 16/22 | 21/22 | 16/22 |

Hybrid preloaded and incomplete controls use zero provider calls, preserving the existing usable-core policy. This saves API work and latency but also preserves intentionally incomplete coverage. Direct ignores the fixture and regenerates. Cold Hybrid has additional mapping, independent verification and persistence overhead, and the failed cold kneifen observation remains included. The full planned six-verb matched table and actual incomplete cells remain in database-state-summary.csv; the three-verb sensitivity table does not replace it.

## Performance and financial efficiency

| Architecture | All-executed mean s | Median s | P95 s | Clean mean s | Cache-hit median s | Physical calls | Input / output tokens | Reasoning subset |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Database only | 0.293 | 0.216 | 0.460 | 0.293 | 0.431 | 0 | 0 / 0 | 0 |
| Direct LLM | 12.304 | 12.257 | 19.060 | 12.391 | NA | 82 | 20360 / 34151 | 7081 |
| Hybrid | 25.037 | 29.628 | 52.130 | 22.455 | 0.973 | 209 | 204962 / 60848 | 14249 |

Latency uses the registered application-service boundary. Database creation, fixture setup and gate warmup are outside it; safe wire archive I/O is inside provider work and durable checkpoints are outside the timer. P95 uses nearest rank; an even median uses the midpoint. Direct firstUsableMs is a completion-boundary fallback, not streaming time-to-first-token. Raw provider durations, minimum/maximum, all/clean/usable/cache summaries and exact request measurements remain exported.

The continuation contains 291 distinct physical attempts: 146 token-count calls and 145 generation calls (including 52 verification generations). There are 289 original response records and two transport-failure records, with no missing continuation terminal record. The original interrupted prefix has seven additional count attempts, six TLS failures and one missing terminal. These batches remain separate. Known continuation spend is USD 1.3237847; original known generation spend is zero. Unknown generation reserve USD 0.043525 is retained separately and is not an actual charge or guaranteed invoice amount. One additional continuation token-count row and two initial count rows retain unknown state at zero configured count price.

Hybrid known spend splits into mapping USD 0.0040447, content USD 0.4926900 and verification USD 0.4448200 (47.2% of Hybrid known generation cost). Direct known spend is USD 0.3822300. Reasoning tokens are already a subset of output and are not billed again. All 144 successful generation receipts report zero cached input tokens; provider prompt cache receipts and canonical database reuse are distinct measures. These are configured usage/rate calculations, not independently reconciled provider invoices.

## Verifier effectiveness

The archive recovers 544 original candidate decisions with unambiguous owner/sense/gloss/individual-definition context: 529 pass, 13 review, two reject. Independent classification gives 510 correct acceptances, 19 uncertain/qualified acceptances, 13 pending-review decisions and two disputed rejections. Accepted assessable content is 510/510 correct after exclusions; this is not 529/529 universally proven correct. No independently incorrect candidate class exists, so specificity and the requested class-conditioned recall remain NA. No causal accuracy advantage is inferred merely from separate verification.

Nineteen independently acceptable original definitions are confirmed absent from the corresponding canonical null-definition binding. This includes passed siblings withheld with a pending set; a pass decision alone does not establish publication. Representative disputed rejections: V000180/J000775 (verschweigen → conceal) and V000422/J000255 (flüstern → speak in a whisper). Original reason translation_mismatch, original text, exact canonical IDs and null definitions are retained. The analyst disputes the linguistic rejection, not the fact that the product conservatively withheld publication. Human adjudication remains outstanding.

## Offline break-even and historical context

Five comparable same-verb/same-query clean cold-generation/preloaded-reuse workload cells support exploratory cost models. Individual modelled crossings are four requests for kniff and sollen, five for sollte, aufheben and aufgehoben. The equal-workload mean model crosses at the fifth request. Fresh preloaded databases are a zero-API reuse proxy, not observed repeated querying of each newly generated canonical database. Successful persistence, sufficient later coverage, no further enrichment and fixed prices are essential assumptions. No additional paid call was made for this model. Historical-only calculations from the initial interruption remain in its derived directory and are not substituted for current measurements.

Historical comparison retains the initial four-verb pilot, the post-refinement interrupted attempt, Test02 selected cold linguistic subset, and the current interrupted unseen sample as separate labeled stages. Vocabulary, reference instruments, state/scenario mixes, correlated repetitions and missingness differ. Test02 re-assesses old output and is not a new independent paid trial. No pooling, population significance or isolated causal optimization claim is made.

## Evidence, figures and verification

All original available exports, journals, checkpoints, wire bodies, failures and read-only canonical evidence are in observations/. 205 disposable databases passed the postflight checks: 13 migrations, 31 application tables, 408 columns, 84 foreign keys, 94 non-primary indexes and 85 check constraints; zero personal rows and zero violations. The application database was not accessed.

Ten reproducible SVG/PNG figures and their Vega specifications are in figures/. The source definition collector and complete-binding assessment are research-only. The measurement freeze remains preserved; 505 inputs matched after measurement and before the subsequent captured analysis-source edits. Later documentation and analysis-path isolation changes four captured files; it does not rewrite the frozen source or alter measured runtime.

The final offline analysis/preflight/interruption suite passes 26/26. The pre-execution research .NET suite passed 189, failed 0 and skipped eight unrelated opt-in environments. An intermediate combined Node run had four historical-path failures; isolating historical derived outputs fixed them and preserved both analyses. See the complete mandatory report for all commands, failures and exact file contents. No product/schema/credential/default changes, commits, pushes or ZIPs were made.

This closes Test03 as a fully documented interrupted evaluation. The 165 unstarted paid slots and unavailable original 14 outcomes remain an explicit scientific limitation; this report does not call the planned 20-verb paid experiment complete.
