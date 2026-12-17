# Metric definitions and denominator audit

The complete calculated metric table is quality-summary.csv,also analysis.json.metrics. Each row records arm,aggregation,metric,numerator,denominator,value,excluded,unassessable,definition,partial handling and limitation. Value is numerator/denominator; denominator0 is NA,not0%. Class shares use all rows in the selected dimension;strict correctness uses only evidence-assessable rows. Counts are not silently converted to accuracy.

## Units

An observation is one frozen scheduled request coordinate. A returned owner association is one lemma/POS/variant matched to its query. A translation binding is one translation together with its source-sense/individual-definition context. An individual definition belongs to a translation; a source-sense definition is counted once per sense rather than once per synonym. A supplied form is one asserted form/slot record. A candidate decision belongs to an archived gate reference,not automatically a published item.

There are24observations per arm. Correct returned owners are8DB/30Direct/24Hybrid;Direct can return multiple valid reverse owners. Exact published export bindings number2/136/122 by arm and258globally,not260becauseDBfixture content is shared withHybrid. The518global review records also include raw candidates and are not518independent lexical samples.

## Accuracy, availability and exclusion

Strict correctness = correct/(correct+partially_correct+incorrect). Partial-inclusive = (correct+partially_correct)/the same denominator. Unsupported,ambiguous_context_dependent and not_assessable are excluded from both correctness denominators but retain separate class-share rows. Missing definitions are not_assessable;not incorrect. Report correct/all supplied bindings alongside assessable-only rates to expose exclusion effects.

Result availability = nonempty owner responses/all24scheduled observations. Failures/empty responses remain in this denominator and in expected common/secondary sense denominators. Identity,POS,owner and inflected-form accuracy denominators contain returned assessable associations;they do not imply100%request availability. Morphology correctness concerns supplied assertions;ownerWithForms and missing availability rows describe exposed metadata. Null unrequested slots do not count as false analyses.

Individual English definition availability = nonempty English definition count/all translation occurrences:14/14,142/142,119/145. Hybrid26missing =14unique non-pass candidate matches +12lineage-uncertain absences. A unique non-pass match and absent text are reported separately from text publication. No absence is retroactively declared an incorrect definition. Source-sense-definition availability is separate;DB/Hybrid projection deliberately exposes none. Direct exposes105source-sense records. Raw Hybrid candidate source assessments are reported in verifier-kind-summary.csv,not silently substituted into exported source availability.

## Context and deduplication

Initial export-only annotations remain in judgments.json. Context-aware translation assessment uses an independently judged raw candidate only for a unique exact complete sense translation-multiset match within the same observation/owner.121links are available;8of9export-context ambiguous Hybrid occurrences become assessable. Export-only and recovered-context results remain separate. Link existence does not publish a missing English definition or change sourceDefinition in the original answer.

Occurrence results count each original request binding. Exact-content deduplication of published exports uses itemId,retaining lemma,source definition,translation and individual definition. Different wording/bindings remain distinct;this is not semantic-type deduplication. Recovered context can differ between otherwise identical exported bindings,so global uniqueness and item counts are export-oriented;context-specific candidate evidence is retained in separate columns/links. Do not interpret these counts as independent lexical sample size. Per-sense source definitions deduplicate by lemma+exposed source text;identities include query/POS/variant;forms include asserted slot values.

## Coverage and semantic structure

The preserved original selected-concept instrument uses original owner/variant and NFC/trim/lowercase/removal of one leading English to plus its exact accepted alternatives. Required concepts total40perarm;covered counts14/36/34. These are not new linguistic precision scores. Additional valid translations are not wrong because absent from this reference.

The independent common inventory contributes64expectedconcept occurrences perarm:lernen12observations x3concepts=36;schlafen4x2=8;können4x4=16;anrufen4x1=4. Supported contextual bindings cover14/63/54. Empty answers retain all expected concepts. Additional reverse owners remain outside these four focal denominators,not incorrect. Secondary inventory84perarm is separately operational and not exhaustive/frequency-weighted. Covered counts0/38/35. Same common concept may support several valid finer constructions;its coverage credit is at most once per observation.

Exact within-sense duplication = repeated normalized translation strings beyond the first/all published bindings. Allobservedcounts0. It is not a semantic synonym/partition error metric. Manual source-based partition judgments assess redundant meanings,coarse merges and artificial splits. Complete semantic redundancy rate is NA forDirect/Hybrid where any relevant partition is unresolved;do not replaceNAwith0. Confirmed-error counts are lower bounds within assessed content,not proof that all unassessed partitions are clean.

## Verification

360archivedcandidate decisions:343pass,10review,7reject. The mapping follows inspected original reference allocation and original candidate arrays;original wire requests are unavailable. Current selected ledgers have one generation/verification pair perjob. No unobserved earlier page is asserted or reconstructed. Candidate context,verdict and publication are distinct.

Correct acceptance = independently correct accepted binary items/accepted correct-or-incorrect items =343/343. Incorrect acceptance =0/343. Correct rejection =independently incorrect rejected binary items/rejected correct-or-incorrect items =0/7;incorrect rejection under the agent assessment=7/7. Pending-review rate=10/360,not a rejection rate. The10pending contain9judgedcorrect and1partiallycorrect. Unbound current decision rate=0/360 only for this retrospectively mapped archived subset,not global evidence completeness. Partial/unsupported/ambiguous/NA are nonbinary;pending outcomes stay separate. No human adjudication is implied by these labels.

There is no independently incorrect class here,so global precision/recall,error-prevention specificity and causal benefit areNA. Conditional acceptance/rejection agreement is descriptive,not evidence that the verifier generalizes. Definition-only decisions:114pass,10review,7reject of131;raw definition correctness130/131strict and131/131partial-inclusive. Onepartial candidate remains pending;none of the published English definitions was gradedpartial.

## Cost and supplementary observations

Historical calls are deduplicated byoriginalcallIDwithin the selected exposure. Known cost sums actualUsd and reports unknown-settlement counts separately. Count calls have zero billed-token fields;countedInputTokens is not double-billed as usage. Reasoning tokens are already a subset ofoutput. No new paid API call occurred. Verification cost sums role=verification calls;call durations are not a counterfactual end-to-end speedup. Means and nearest-rank percentiles use scheduled selected latencies;allprimary observations happen to be clean.

Workload slices separate16empty from8preloaded/incomplete observations. Supplementary all-recorded and matched-four-case/cold/repetitions1/2 subsets are labeled separately. Initialized execution requires a recorded state.storage;unstarted placeholders remain scheduled but not executed. Exact matching transfers a recorded annotation;unmatched content remainsunassessed. Supplementary accepted/rejected raw text not independently scored is not assumed correct or incorrect. No pooled interrupted+separate batch,causal implementation-effect estimate,statistical significance or population accuracy is computed.
