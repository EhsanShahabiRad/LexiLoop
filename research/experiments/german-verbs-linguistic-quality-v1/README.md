# Test 02 research package

This removable research directory performs an offline, source-based linguistic evaluation of preserved experimental answers. It does not import the product, connect to PostgreSQL, call an AI provider or regenerate responses. Start with RESULTS.md, then limitations.md. The complete task audit is Documents/Reports/2026-12-14_Independent_Linguistic_Quality_Evaluation_Report.md.

## Reproduce from the repository root

Requires the preserved original run/postflight files identified in experimental-sources.json and Node with ES-module/node:test support. Verified using Node24.24.0. No package install is required.

~~~powershell
$test02Output = Join-Path $env:TEMP ('lexiloop-test02-' + [Guid]::NewGuid().ToString('N'))
node .\research\experiments\german-verbs-linguistic-quality-v1\analyze.mjs . $test02Output
node --test .\research\experiments\german-verbs-linguistic-quality-v1\analyze.test.mjs
~~~

The output path must not already exist. Analysis verifies the selected source coordinates and exact prepared JSON content, consumes recorded judgments and source records, and writes deterministic new JSON/CSV outputs. It refuses to overwrite an existing output directory. Original research freezes/observations are read-only inputs. A native CLI output reports 48 primary requests, 72 total observations,518 unique records, 360 archived verifier decisions, 29 item review flags and USD0 additional API cost. Nine tests pass.

To reproduce masked preparation separately:

~~~powershell
$test02Prepared = Join-Path $env:TEMP ('lexiloop-test02-prepared-' + [Guid]::NewGuid().ToString('N'))
node .\research\experiments\german-verbs-linguistic-quality-v1\prepare.mjs . $test02Prepared
~~~

This produces items,occurrences,observations,verifier and preparation metadata. The committed preparation metadata adds methodological explanation; its four core data tables are exactly re-derived by analysis. No source download or new linguistic assessment is performed during reproduction.

## Files and interpretation

- PROTOCOL.md/sample-selection.json/evaluation-rubric.json: frozen selection, classification and documented method amendments.
- experimental-sources.json/reference-sources.json/independent-sense-inventory.json: original experiments, independently accessed lexical facts and separate operational sense instrument.
- items.json/judgments.json: masked unique content and source-based annotations. Neither is human gold.
- observations.json/occurrences.json/verifier.json: original coordinates and unblinding maps; original gates remain in their preserved postflight files.
- published-candidate-links.json: conservative original-context recovery; original exposed sourceDefinition fields remain unchanged.
- partition-judgments.json/partition-review.csv/semantic-review.csv: source-based partition inspection,unresolved grouping and narrow exact repetition.
- lexical-review.csv/translation-review.csv/definition-review.csv/morphology-review.csv/sense-coverage.csv/verifier-review.csv: traceable item/observation results.
- quality-summary.csv/comparative-summary.csv/workload-slices.csv/verifier-kind-summary.csv/analysis.json: computed numerators,denominators,exclusions and results.
- supplementary-summary.csv/supplementary-binding-review.csv: distinct historical identities,execution bounds and exact-match annotation transfer. Supplementary transfer retains the recorded export-context labels; it does not invent context links across different runs.
- manual-review.csv: agent disagreements,uncertainties and contextual form records with resolution status. A review flag is not an error count.
- metric-definitions.md: interpretation of counts,rates,deduplication and NA.

CSV uses UTF-8,quoted fields,embedded-quote escaping and NA for null/unavailable values. Some fields contain JSON arrays/objects. Open through a CSV importer rather than assuming one field cannot contain a newline. Source IDs resolve to exact URLs,sections,access status and concise paraphrased support in reference-sources.json. Source evidence pointers are lookup references,not copied dictionary articles.

Every research artifact and all added tool code are contained here. Removing this directory later removes this evaluation package without changing product runtime;preserve or archive it first if dissertation evidence is still required. No deletion is performed by these tools. Test03 or paid benchmarking is not started.
