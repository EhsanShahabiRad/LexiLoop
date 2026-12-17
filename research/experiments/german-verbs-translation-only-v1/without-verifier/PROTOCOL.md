# Test04A:database-assisted translation-only generation without verifier

Status:implementation and provider-free preparation;read-only calibration authorization and subsequent fresh financial approval remain required. No paid observations have been generated.

## Design and vocabulary

Reuse exactly the20 final Test03 canonical infinitives and40 original query identities. The frozen Test03 reference is authoritative,including atomic erkundigen/vergewissern headwords. These are previously evaluated verbs,not an unseen sample. Schedule order is repetition1 then2,original verb order,lemma then inflected form:80 independent translation-generation operations. No translation output is reused. Original query forms identify observations but the producer receives the same infinitive for all four observations of a verb.

## Read-only database calibration

A separate explicit approval identifies the exact host,port,database and username before any connection. The proposed existing application target is localhost:5432/lexiloop_dv;no access is implied by this protocol. The calibration uses a session configured default_transaction_read_only=on and a read-only repeatable-read transaction,verifies server-side identity/read-only mode,then selects an existing German verb outside the20 experimental lemmas. Prefer gehen,then machen;require a searchable finite form with mood,tense and person plus a grammar profile. No lexical import,fixture construction,migration or AI service is allowed.

Invoke the actual EfDictionaryLookupService.LookupAsync path with LanguagePairId=null and a current-user accessor that throws if called. The lookup retrieves its full existing graph,including forms and grammar profiles (and existing translations,pronunciations and examples where present);no personal data is requested. This is a conservative full-lookup retrieval proxy,not a minimal grammar-only SQL query.

Measure5 lemma warmups,5 form warmups,then50 alternating lemma/form pairs. Connection/transaction setup,selection and raw checkpoint IO lie outside the timer;language queries,graph retrieval and DTO mapping are inside. Reuse one unpooled open connection and one DbContext with AsNoTracking. There is no application answer cache. PostgreSQL/OS caches are warmed by actual access,not cleared. Retain every warmup and measured failure. Report mean,median,nearest-rankP95,min,max,sample standard deviation(n-1),success and failure counts for both query types and combined.

T_database is the median of all successful measured retrievals,provided all100 measured attempts occurred and each query type has at least one valid retrieval. Freeze it before paid output;Test04B must reuse the exact same value. A single existing verb is only a proxy,not evidence of successful retrieval of the20 experimental verbs.

## Producer and structural contract

Only the predetermined canonical infinitive is dynamic input. Fixed instructions specify German-to-English translation only. No query form,grammar,identity resolution,existing translation,definition,reference,concept or assessment judgment reaches the provider. The response content is a JSON array of strings,without an object wrapper. Responses text format is used because strict Structured Outputs requires an object root;the array schema is locally validated. No online verifier,semantic repair,regeneration or semantic filtering exists.

Model/reasoning/timeout/output cap are the final Test03 Hybrid content settings:gpt-6.2-sol,medium,75seconds,4096output tokens including reasoning. No explicit prompt-cache key/options are sent. Store=false and service_tier=default. Preserve receipts for any implicit cached-input tokens and calculate their configured discount separately. Unexpected cache writes or untrustworthy usage retain reservation and stop allocation. Provider response cap1MiB,array payload64KiB,1024elements,1024characters/string are generous structural resource bounds,not semantic coverage limits.

NFC normalization and outer whitespace trimming are the only transformations;record every change and retain original JSON/text. Preserve every original element,including malformed elements and duplicate strings. Exact original-string duplicates are a structural failure,not removed content;normalized repeats are separately counted. No synonym deduplication is attempted. Stable candidate IDs use observationID:C0001,etc.,in original array order. Future Test04B receives exact originalText with these IDs,never a normalized replacement.

## Measurement and accounting

The generation-stage timer covers request preparation,input-token counting,rate admission,generation,response parsing and structural validation. Raw evidence/checkpoint IO is separately timed and subtracted;budget-journal IO remains included. Logical stage latency is measured even on failed initialized operations. Unstarted operations have no fabricated duration. EstimatedCombined(i)=T_database+GenerationStage(i);compute summary statistics from individual sums,never by adding aggregate percentiles. Alternative fixed DB mean/P95 assumptions are offline sensitivity estimates. No streaming first-token or real application end-to-end latency is claimed.

One existing BenchmarkLedger spans all80 observations. Preserve finite budget,expiry,conservative pre-count reservation,write-through budget journal and a machine-wide shared one-shot approval lease. The limiter permits20 physical attempts/minute and2 in flight;the schedule is sequential. Count endpoints are separate zero-priced configured physical attempts. Reasoning tokens are already part of output;never add them again. Unknown generation billing stops all future dispatch with its reservation retained. Count failures also stop this experiment. No automatic retry exists. Ordinary content failures are observations,not opportunities to regenerate.

Proposed budgetUSD5/four hours is not spending permission. First complete calibration,freeze inputs,validate80 slots,check TLS/pricing/checkpoints and provider-free tests,then obtain explicit financial approval. Historical approvals are not reused. Maximum theoretical80-call reservation under the4096input count cap and4096output cap at2/10USD per million isUSD4.9152,excluding no invented charges;typical input should be far smaller. Exact preflight expectation will be reported before approval.

## Independent assessment and Test04B

Reuse the unchanged53common/28secondary reference inventory. Review exact canonical-infinitive/original-translation bindings against independent lexical sources. No sense association is inferred from a bare English string. Classify correct,partially_correct,incorrect,unsupported,ambiguous_context_dependent,not_assessable. Use only independently justified unambiguous concept links for lower-bound coverage;possible context-dependent links are separately recorded without credit. Do not copy full-entry historical judgments into isolated-string judgments. Record occurrence and distinct-binding metrics with all denominators/exclusions. This is source-based agent-assisted assessment,not human-expert validation;prior reference knowledge limits blinding. Freeze judgments before Test04B and never pass them to its verifier.

paired-verifier-contract.json fixes the later verifier instructions,profile,schema,decision meanings,eligible observations,exact candidate IDs and pass-only filtering. It authorizes no verifier execution. Test04B must use these same generated candidates without adding or rewriting any translation.

## Historical comparison

Match Test03 empty-state/cold observations by verbID,original query kind and repetition for Direct LLM and Full Hybrid. Preserve missing historical cells and their original identifiers;do not substitute other database states. Compare actual generation-stage and estimated combined latency distinctly,cost,tokens,physical attempts,availability,correctness and compatible lower-bound coverage. Historical full entries contain source senses,individual definitions and morphological resolution;flat lists are not functionally equivalent. Differences are descriptive,not caused solely by verifier removal.

## Scope and stopping

Research artifacts only. No product defaults,API/frontend,canonical documents,schemas,migrations,dependencies,lexical data or personal data change. No80trial databases,no artificial WordSense,no actual resolution or grammar preservation measurement for experimental verbs. Preserve all earlier evidence;no hashes,commit,push or ZIP. Stop after Test04A.
