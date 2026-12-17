# Test 02 — Independent linguistic quality evaluation

Date: 14 December 2026, Europe/Berlin. Status: completed as a source-based agent-assisted evaluation, **not human-verified gold**. Additional paid API cost: **USD 0.00**. No product, database, schema, model, prompt, threshold or frontend change. Test 03 was not started.

## Findings supported by this sample

Both Direct LLM and Hybrid returned usable results in all 24 selected observations per approach. No independently demonstrated incorrect published translation or English definition was found in the selected material. This is a small, familiar four-verb sample with excluded ambiguous items; it does not establish error-free behavior or architectural superiority.

The main observed differences are definition availability, reuse, coverage and cost. Hybrid published 119 individual English definitions for 145 translations, compared with Direct's 142/142. Its preloaded/incomplete snapshots were reused without provider calls, retaining their limited inventory. On the separate independent common-sense instrument, Direct covered 63/64 expected concepts and Hybrid 54/64. Both covered 40/40 common concepts on the 16 empty-snapshot requests per approach. Thus the overall Hybrid coverage deficit in this sample is concentrated in reused preloaded/incomplete data, rather than a failure to generate those common concepts from an empty snapshot. Coverage is an operational inventory measure, not proof of exhaustive lexical completeness or a product-contract violation.

The archived verifier evidence contains one definition the agent flags as partially correct and left for review, seven rejected definitions the source-based agent regards as linguistically acceptable, and nine acceptable definitions left pending. These findings do not establish that verification improves published accuracy enough to justify its extra cost. All disagreements remain candidates for manual adjudication.

## Frozen sample and provenance

The sample was frozen before linguistic judgments: all original twelve cases, repetitions 1 and 2, cold scenario, from run f1f9ab91-6406-4db3-a252-97e16cfdf36a. The 48 Direct/Hybrid observations are primary; the corresponding 24 Database-Only observations are supplementary. No outcome-based filtering occurred. All selected primary observations happen to contain usable results; failures and pending outcomes in earlier/separate sources remain represented in supplementary artifacts.

Cold describes the trial scenario, not necessarily an empty database. Each arm has 16 empty-snapshot and 8 explicitly preloaded/incomplete-snapshot observations. Cases include infinitives, inflected forms, preloaded lookups, an incomplete entry and English reverse lookup. The interrupted run remains incomplete; the separately approved batch 6446335e-db10-470b-92f6-e1b70d2586ff remains a separate experiment and is never pooled into the primary comparison.

Every row links the original run, trial order, repetition, case and JSON pointer. The source catalog inventories thirteen raw run files, protocols/plans/profiles/references, analysis tools and six relevant report narratives. Aborted instrumentation and DB preparation runs are provenance, not valid replacement comparisons.

## Assessment method and context recovery

Established dictionary/grammar sources were accessed independently of the generation and verification models. The source catalog records names, URLs, access dates, sections, concise supporting facts and access limitations. Principal sources include [Duden](https://www.duden.de/rechtschreibung/lernen), [Collins](https://www.collinsdictionary.com/dictionary/german-english/lernen), [Langenscheidt](https://en.langenscheidt.com/german-english/lernen), [Verbformen](https://www.verbformen.com/conjugation/lernen.htm) and the [Leibniz Institute for the German Language](https://pub.ids-mannheim.de/abgeschlossen/opal/pdf/opal2013-1.pdf). Consult reference-sources.json for the exact entry supporting each item. DWDS access failed and supplies no judgment evidence. Search extracts are explicitly distinguished from fully accessible entries. PONS and Langenscheidt are not counted as independent publisher families. Conjugation tables, rather than potentially unreliable generated explanatory prose, support morphology.

The masked item view contains 518 exact-content records: 389 translation/definition bindings, 36 forms, 13 identity associations and 80 distinct raw source-definition records. It excludes approach/verdict/frequency labels. All 518 were source-assessed. Schema inspection exposed one verifier example before annotation, and later provenance/context linking necessarily unmasked evidence; this is partial bias reduction, not a fully blinded study. No human expert adjudication occurred.

There are 258 globally distinct **published export bindings** across all arms. Direct has 136 and Hybrid 122; DB-Only's two bindings are also present in Hybrid. Exact-content deduplication preserves wording and binding differences and is not semantic deduplication. Repetitions, cached fixtures and multiple equivalents do not create independent lexical samples. The four familiar lemmas remain the effective lexical clusters.

A material measurement limitation was discovered: BenchmarkDatabase.ProjectAsync sets SourceDefinition to null for DB/Hybrid. This is an export limitation, not evidence that PostgreSQL lacks German definitions. Raw Hybrid candidate gates retain source definitions. A documented method amendment recovers context only where the **entire exact translation multiset identifies one candidate sense and one published sense within the same observation and lemma**. This links 121 of 131 empty-snapshot Hybrid translation occurrences. The original sourceDefinition fields and export-only judgments remain unchanged; recovered context, candidate IDs and pointers appear in separate columns and published-candidate-links.json. No candidate is regenerated and verifier verdicts are not linguistic authority.

Export-only Hybrid review has nine context-dependent translation occurrences. Eight become assessable using unique original-source context, leaving one unresolved occurrence. The context-aware primary figures below use these supported links. Where a repeated bare learn can belong to more than one sense, the method refuses to guess. Partition judgments remain conservative and do not automatically become complete because a source link exists.

## Primary comparison

Correctness denominators contain correct, partially correct and incorrect items. Unsupported, ambiguous and not-assessable items are reported separately and excluded. Partial-inclusive rates are available separately in quality-summary.csv; they equal strict rates for published translations/definitions because none of the published assessable items was graded partially correct. Candidate definitions have a separate partial item.

| Metric | DB Only, supplementary | Direct LLM | Hybrid |
|---|---:|---:|---:|
| Result availability | 8/24 (33.33%) | 24/24 (100%) | 24/24 (100%) |
| Correct lemma/POS/owner associations returned | 8/8 | 30/30 | 24/24 |
| Translation occurrences | 14 | 142 | 145 |
| Correct translation occurrences, using available traceable context | 14 | 141 | 144 |
| Ambiguous/context-dependent translations | 0 | 1 | 1 |
| Incorrect / unsupported translations | 0 / 0 | 0 / 0 | 0 / 0 |
| Strict assessable translation correctness | 14/14 | 141/141 | 144/144 |
| Correct/all published translations, including ambiguity | 14/14 | 141/142 | 144/145 |
| Exact export-binding count | 2 | 136 | 122 |
| Deduplicated correct / assessable bindings | 2/2 | 135/135 | 121/121 |
| Published individual English definitions | 14/14 | 142/142 | 119/145 (82.07%) |
| Strict correctness of published English definitions | 14/14 | 142/142 | 119/119 |
| Missing individual definitions, total | 0 | 0 | 26 |
| Missing with recoverable non-pass candidate evidence | 0 | 0 | 14 |
| Remaining absence with withholding lineage uncertain | 0 | 0 | 12 |
| Independent common-sense coverage | 14/64 (21.88%) | 63/64 (98.44%) | 54/64 (84.38%) |
| Independent secondary/specialized coverage | 0/84 | 38/84 | 35/84 |
| Preserved original selected-concept coverage | 14/40 | 36/40 | 34/40 |
| Supplied forms correct / assessable | 10/10 | 86/86 | 18/18 |
| Returned inflected-query associations correct / assessable | 2/2 | 10/10 | 10/10 |
| Exact repeated translation text within one sense | 0/14 | 0/142 | 0/145 |
| Complete semantic redundancy rate | 0/14 in supplied fixture | Not assessable | Not assessable |
| Archived pending-review candidate items | Not applicable | Not applicable | 10/360 |

Lexical association denominators count every returned owner, including valid additional reverse-lookup entries. They are not request availability denominators. Reverse English learn returned such supported owners as erlernen, erfahren, sich aneignen and dazulernen; absence from the original four-verb reference does not make these fabricated or wrong. Reflexive dictionary citation and internal variant-code conventions are explicitly distinct from an independently certified lemmatization standard.

Direct exposes 105 source-sense definitions, including English source descriptions in reverse results and German descriptions otherwise. One broader handling/compatibility description remains unsupported beyond its documented personal-relationship core. DB/Hybrid source-sense-definition correctness in the benchmark projection is NA because those fields are deliberately null. Separately, the 82 archived Hybrid source-sense decisions involve 80 distinct source texts, all supported in this agent assessment.

No supplied morphological assertion was demonstrated false. Joined finite anrufen is licensed in verb-final syntax, even though a main-clause conjugation table displays rufen an; four such contextual form records are flagged for manual review. Missing lazy grammar slots, fewer exposed forms, and omission of non-query forms by the benchmark are availability differences, not incorrect morphology.

The new common/secondary inventory was frozen separately before output labeling. It does not replace the original selected-concept rubric. Differences between those coverage measures reflect different instruments and should not be described as changed old benchmark scores. Secondary coverage is neither frequency-weighted nor an exhaustive dictionary recall estimate.

## Sense partitioning and duplication

The source-based review inspected 49 unique per-owner sense lists and retains 15 partition records requiring contextual/manual adjudication. Broad ability/opportunity groupings can be pedagogically coarse without necessarily being incorrect merges; general learning, experiential learning and learning-how constructions can be distinguished without necessarily being artificial splits. Identical gloss text across different documented senses is not automatically a duplicate. Synonymous equivalents inside a sense are legitimate.

No definite redundant or incorrect partition was established in the assessed material. However, complete semantic redundancy rates for Direct and Hybrid are **NA**, rather than fabricated zeros, because some partitions lack sufficient context or need adjudication. Export-context partition limitations remain separate from lexical context recovered for individual translations. semantic-review.csv, partition-review.csv and partition-judgments.json expose these limits; the exact text repetition metric is a different, narrower calculation.

## Verifier effectiveness

Original postflight gates and call ledgers provide 360 candidate-level decisions across the 16 empty-snapshot Hybrid observations. There are 16 identity, 82 source-sense, 131 translation and 131 individual-definition decisions. The selected ledgers expose one generation and one verification per job. This evaluation does not infer a missing earlier page from a model-generated reference name. Original wire requests are not archived; reference allocation follows inspected implementation and is therefore a documented retrospective binding limitation. No missing candidate or decision is reconstructed.

| Candidate dimension | Pass | Review | Reject | Independent result |
|---|---:|---:|---:|---|
| Identity | 16 | 0 | 0 | 16 supported |
| Source sense | 82 | 0 | 0 | 82 supported occurrences |
| Translation | 131 | 0 | 0 | 131 supported in original context |
| Individual definition | 114 | 10 | 7 | 130 correct, 1 partially correct |

Conditional on these recoverable bindings and the agent's source judgments: correct acceptance is 343/343 accepted binary items; incorrect acceptance is 0/343; correct rejection is 0/7 rejected binary items; the seven rejected items disagree with the agent's linguistic assessment. Pending review is 10/360 (2.78%), comprising nine judged acceptable and one partially correct item. Pending items are never relabeled as rejected. No current decision was unbound by the deterministic mapping, but this does not establish complete future/lifecycle evidence availability.

Nine passed individual definitions are not present as exact text in the published answer and have a non-pass sibling in the same original sense bundle. This is consistent with the implemented all-members definition-set policy; it is not proof of an incorrect individual pass or a complete database lineage. Fourteen missing published definitions have unique recoverable non-pass candidate matches; the other twelve remain explicitly uncertain as to lineage. Candidate text, pass/review/reject, translation publication and exact definition publication are separate columns.

Representative findings:

- J0267, lernen / learn by heart: the words-or-music material restriction is flagged as a possible semantic narrowing compared with the general memory idiom. It is partially correct in the agent rubric and remained in review. See [Collins by heart](https://www.collinsdictionary.com/dictionary/english/by-heart), D_lernen and L_lernen. This disputed grade requires manual confirmation.
- J0360, schlafen / sleep: the archived definition describes the sleep state in contrast with being awake. It was rejected for relying on the related noun; the source-based assessment treats the meaning as acceptable, while acknowledging possible pedagogical/circularity criticism. See [Cambridge sleep](https://dictionary.cambridge.org/us/dictionary/english/sleep), D_schlafen and C_schlafen. A semantic rejection is not automatically justified by a style preference.
- J0340/J0342, not pay attention: the definitions describe failure to notice a situation requiring alertness. Rejection versus acceptable concise paraphrase requires manual adjudication rather than treating the verifier's explanation as truth.
- J0343/J0345/J0351/J0353: definitions of the sexual construction were rejected for scope or construction wording. The agent considers their contextual meaning defensible using independently consulted sleep-with/have-sex equivalents; exact scope and learner-facing wording remain disputed review items, not human-confirmed verifier errors. See [Collins have sex](https://www.collinsdictionary.com/sentences/english/have-sex), D_schlafen and C_schlafen.
- J0162/J0163, können: personal compatibility is documented, but extending the elliptical construction to animals/objects was not established by the consulted entries. Unsupported does not mean incorrect. J0162's translation association remains context-dependent; its supplied English definition can still be semantically coherent for the proposed English expression.

There is no independently incorrect candidate class in this archived primary subset. Error-prevention specificity, global recall and causal accuracy improvement are therefore not identified. No representative definitively incorrect published example is manufactured to fill a report section. These observations support investigating overconservative holding/rejection and incomplete learner-visible context; they do not justify weakening the verifier or changing runtime in this task.

## Historical cost, latency and reuse

These are previously incurred measurements from the same selected observations, not new charges. All selected billed calls have known settlement. Input/output counts exclude preflight token-count estimates from billed totals; reasoning tokens are an output subset, not an additional billable token bucket.

| Historical measure, 24 observations per arm | DB Only | Direct LLM | Hybrid |
|---|---:|---:|---:|
| Known API cost, USD | 0 | 0.1931280 | 0.5919856 |
| Mean end-to-end cold-scenario latency | 0.381 s | 11.522 s | 27.010 s |
| Median latency | 0.312 s | 10.462 s | 35.935 s |
| Paid response calls | 0 | 24 | 64 |
| Verification response calls | 0 | 0 | 32 |
| Input tokens | 0 | 12,204 | 126,291 |
| Output tokens | 0 | 16,872 | 38,644 |
| Recorded canonical/cache reuse observations | 8 | 0 | 8 |

Hybrid verification cost USD0.2796140, approximately 47.23% of its selected API cost, with 224.156 seconds summed verifier-call duration. Summed call duration is not independently removable wall time and does not establish a counterfactual speedup from removing verification. The workload-wide Hybrid cost is about 3.07 times Direct's and mean latency about 2.34 times; these ratios are descriptive, not general price/performance estimates.

The matched empty-snapshot slice is more informative for generation: Direct/Hybrid both return 16/16 and cover 40/40 common concepts. Direct publishes 90/90 definitions at USD0.1192120 and mean10.470s; Hybrid publishes105/131 at USD0.5919856 and mean40.050s. More Hybrid translations are not automatically higher quality. The 8 reused Hybrid observations incur no provider calls, average0.929s and retain14/24 common concepts, compared with Direct's regenerated23/24 in that preloaded/incomplete workload. This exhibits a reuse/cost benefit and an inventory-coverage trade-off, without any new database verification in this task. Recorded persistence/re-read semantics and historical cache flags are evidence of the existing benchmark path, not certification of every production concurrency state.

## Supplementary before/after evidence

All six requested experimental source families are inventoried. Earlier content inherits an independent judgment only on an exact complete linguistic-content match; every other item is marked unassessed. supplementary-binding-review.csv preserves the original pointer and matching reviewed item. Thus no earlier unmatched error count is silently presented as zero linguistic errors.

For the shared four-case, first-two-repetition cold Hybrid diagnostic subset:

| Source | Available / scheduled | Original selected concepts | Definitions / translations | Independently matched bindings |
|---|---:|---:|---:|---:|
| Initial corrected pilot | 5/8 | 7/10 | 27/29 | 3/29 |
| Context-packing comparison | 8/8 | 10/10 | 51/57 | 3/57 |
| Concise diagnostic | 8/8 | 10/10 | 68/73 | 8/73 |
| Current final-run subset | 8/8 | 10/10 | 59/75 | 75/75 |

The five optimization conditions and separately approved batch have their own rows and identities in supplementary-summary.csv. Repetition3 in the separate batch is not substituted for repetitions1/2. Differences in availability and original selected concepts are observable. The limited independently matched earlier content does **not** support a reliable before/after semantic error-rate or verifier-effectiveness estimate. No unmatched definition, candidate or decision is regenerated to close that limitation. Model randomness, settings, vocabulary inventory and failure state can all contribute; individual code refinements are not isolated causal treatments.

## Scientific limits and remaining review

See limitations.md, manual-review.csv and partition-judgments.json. There are29 flagged item records, including verifier disagreements and export-only ambiguities subsequently resolved where unique context exists, plus15 partition judgment records requiring further review. These are review records, not29 proven linguistic errors. No unavailable human approval is implied.

The evidence supports reliable-looking observed lexical output, measurable reuse, and a conservative definition-availability trade-off. It does not establish superior linguistic accuracy for Hybrid, a causal accuracy benefit from verification, exhaustive meaning coverage, human-expert validation, statistical significance, or generalization to unseen verbs. The next research recommendation is a separately approved unseen-verb evaluation with a frozen independent reference, stratified ambiguity/separability/morphology, identical snapshot conditions and archived candidate/decision/publication lineage. It is **not executed** here.

## Reproduction

Run the commands in README.md from the repository root. The offline analyzer re-derives and checks the selected artifacts against preserved original observations, consumes recorded source judgments, and refuses to overwrite an existing output directory. It does not re-fetch dictionaries or generate new linguistic opinions. Nine Node tests pass. Backend/frontend builds and database checks were not run because no product or schema change occurred. See the complete mandatory task report for all files, content, commands, intermediate authoring failures, preservation checks and limitations.
