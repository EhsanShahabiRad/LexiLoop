# Test 03: Extended unseen German verb evaluation

Status: reference and measurement preparation; paid execution is NOT authorized.

This is the final planned paid dissertation benchmark. No product optimization, application migration deployment, application database access or new feature is in scope. All historical evidence remains separate.

## Vocabulary and independent reference

Exactly 20 eligible lexical targets are fixed in vocabulary-selection.json. Unseen is bounded to 761 inspected local research, test and diagnostic files plus prior measured query inventories; it does not mean unseen during model training. Generic fixture/import occurrences do not alone exclude a lemma. Dürfen and mögen were previously targeted in source-reviewed references; nachlassen was a selected capacity-reference owner. Replacement order gives sollen, then tasten because no further eligible listed modal remains, and ausweichen. Final primary counts: Regular 5, Irregular 3, Modal 1, Separable 3, Inseparable 3, Reflexive 2, Polysemous 3. Category counts are small and not mutually exclusive linguistic classifications.

Reference: 53 operational common concepts and 28 selected secondary concepts, independently source-based and agent-assisted, NOT human-expert gold or exhaustive frequency-ranked dictionary coverage. Definitions are original concise paraphrases. Sources and restrictions are per item in reference-dataset.json and reference-sources.json. Duden, Collins and supplementary Netzverb/Langenscheidt were consulted as recorded; inaccessible URLs are explicitly excluded. PONS and Langenscheidt are one publisher family. Ambiguous forms retain multiple valid analyses; an atomic reflexive query is distinct from a complete grammatical sentence. Citation forms sich erkundigen and sich vergewissern have atomic canonical/submitted headwords erkundigen and vergewissern; no invented alias is seeded.

## Design and schedule

Study A: 20 verbs x lemma/form x 3 arms x 2 repetitions = 240 empty-state requests. Study B: V01 basteln, V05 kneifen, V08 sollen, V10 aufheben, V16 erkundigen, V18 streichen x 2 queries x preloaded/incomplete x 3 arms x 2 repetitions = 144 additional requests. Reuse Study A empty observations for Study B. Total exactly 384: 128 per arm; empty 240, preloaded 72, incomplete 72. Lexical N20 overall and N6 matched. Two queries and two repetitions are correlated observations, not independent lexical samples.

The existing runner executes repetition -> cold scenario -> frozen case order -> rotating arm order. Each case interleaves all three arms; repetition two rotates direct_llm, hybrid, db_only. This is balanced, deterministic and not fully randomized. Case order groups a verb and its states, so temporal/provider effects remain limitations. execution-schedule.json defines all 384 slots. build-plan.mjs verifies exact derivation without rewriting frozen inputs.

## Fixtures and isolation

Thirteen semantic snapshots: one empty, six preloaded and six deliberately incomplete. Preloaded contains one independently authored English translation/definition per common concept, source definition, atomic owner, infinitive and all verified analyses of the selected form. It is not exhaustive. Incomplete removes the final listed common concept and the first retained translation definition, preserving at least one usable translation and the correct searchable form. snapshots.json records exact omissions before execution.

Every measured observation initializes its own fresh randomly named lexiloop_benchmark_* database. No state carries across repetitions, queries or arms. The existing guarded initializer reproduces the current schema using existing migration definitions only inside each new disposable database; no application database is opened and no application migration is deployed or changed. The actual user, port and data_directory must match the finite authorization before any trial database creation. Databases are retained, never reset or dropped. Direct LLM ignores the equivalent initial data; Database Only never invokes a provider. The supplementary fixture verification is not a measured benchmark.

The previous research cluster failed startup due to missing pg_notify and was not repaired. The new isolated Test03 directory and port are in financial-preflight.json; fresh paid approval must name that target. Host is 127.0.0.1, user lexiloop_test, port 55480. The server binds loopback only.

## Frozen AI configuration and measurement boundary

Exact previous final-comparison profiles are preserved in profiles.json: mapping Luna/none, content/verification/direct Sol/medium, concise producer/verifier, context packing enabled, explicit experimental prefix caching disabled, optimization null. Model identifiers, rates, 4096 output-token limits and 20/75 second profile timeouts are fixed. Application-service boundary and 180 second request timeout remain unchanged. Current product validation/quality policies remain unchanged. Existing 20 physical calls/minute and two-in-flight controls remain. No .env change or model selection is performed.

Initialization, fixtures and Hybrid gate warmup are outside request timing as in the previous factory. All-executed and clean latency are separately reported; existing firstUsableMs fallback semantics are marked. The opt-in research HTTP archive adds local file I/O inside provider-call execution; this common evidence overhead is disclosed rather than assumed zero. Historical latency differences cannot be attributed solely to architecture improvements.

## Evidence and accounting

Use benchmark-run-evidence, preserving the normal runner, rate limiter, finite run ledger, one-shot approval and no-retry behavior. Wire evidence v1 records original sanitized JSON request/candidate/verifier response with trial binding and a unique request ID. It omits all headers/credentials and unrestricted HTTP error bodies; only allowed status/code/type survive errors. Canonical evidence v2 adds exact local word/lexeme/sense/translation IDs and source definitions through guarded read-only extraction. Original benchmark sourceDefinition=null fields remain unchanged.

Original generated text, original verifier references, durable quality gates, canonical IDs and final returned answers are retained separately. Join only unambiguous exact bindings; preserve unavailable/ambiguous lineage as not assessable. A pending candidate is not an incorrect candidate. A passed definition may still be withheld with a sibling; inspect actual publication state. No candidate is reconstructed from a later verdict. Provider errors, incomplete outputs, invalid candidates, uncertain judgments, partial results and unstarted slots all remain visible.

USD10 and four hours are proposed only. An expired, zero-budget disabled template has no spend authority. Fresh user approval of budget/duration/target is mandatory under Test03 section10; no old grant is reused. Recheck prices and source freeze before issuing the one-shot private grant after approval. Stop on budget/expiry/unknown financial exposure. Do not retry unknown calls or automatically resume. Any continuation requires separate explicit authorization and retains the original incomplete run.

## Assessment and analysis

Freeze evaluation-rubric.json and analysis-methods.json before paid output. Review all available published output, plus original rejected/pending/withheld candidates separately. Mask architecture/verdict fields during content-level assessment where feasible, then restore occurrence links. Review exact complete bindings, not isolated gloss strings. Human expert validation is unavailable; uncertainty and manual-review needs remain explicit. Additional valid post-run senses are separately versioned supplementary evidence and never revise the frozen denominator.

Report occurrence and content-deduplicated counts, strict and partial-inclusive correctness with numerator/denominator and excluded uncertainty, morphology availability separately from correctness, source-context availability and definition withholding. Closed exact-match benchmark scoring is diagnostic only and is not linguistic accuracy. Verifier precision/recall/specificity require independent positive and negative classes; otherwise report not estimable. All planned/unstarted/executed denominators remain distinct.

Separate Study A, matched Study B, primary categories and historical studies. Use descriptive statistics; do not pool historical observations or claim significance. Offline break-even uses observed comparable costs with explicit assumptions, never additional paid requests. Future generated figures must show sample sizes, units, denominators and adverse outcomes; none is fabricated before execution. Stop after Test03.
