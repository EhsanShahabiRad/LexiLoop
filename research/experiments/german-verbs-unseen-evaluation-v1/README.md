# Test03 reproduction and evidence

Status: evidence analysis of an interrupted study is complete. Read RESULTS.md and limitations.md before citing any metric. The planned 384-request experiment is not represented as a completed uninterrupted run. No new paid run is authorized by this directory.

## Frozen design and exact evidence

The selection has20 eligible lemmas,40 exact lemma/form queries,three arms,two repetitions,240 empty slots and144 additional matched-state slots. Frozen inputs: PROTOCOL.md,vocabulary-selection.json,excluded-vocabulary.json,reference-sources.json,reference-dataset.json,evaluation-rubric.json,analysis-methods.json,plan.json,profiles.json,snapshots.json and execution-schedule.json. Common/secondary reference denominators remain53/28.

- Initial interrupted prefix: observations/interrupted-20261214-58a187a8/. Fourteen initialized states,seven token-count requests,no generation,original application samples unavailable. Its derived/ subdirectory contains only that initial analysis.
- Separately authorized continuation: observations/continuation-20261214-d60cce44/. Original export run ID8099046c-daa7-47d4-92b9-77b5cb3aeebd. Of370 exported rows,205 are executed and165 are unstarted placeholders. Original journals/checkpoints/wire bodies remain separate.
- USD1.3237847 known calculated cost;one generation remains unknown with USD0.043525 reserved. No retry or automatic further paid continuation.
- assessment-context.json and postflight.json are supplementary read-only extracts;the original benchmark projection is unchanged.
- assessment/items.json contains829 active complete-content records without arm/verdict/frequency. registry.json retains stable IDs,including27 inactive interim records excluded from every metric. judgments.json records source-based agent judgments,not human-expert gold.
- supplementary-assessment-v1.json contains post-output additional/qualified readings without editing frozen primary concepts.
- candidate-lineage.json binds original candidate/verifier files,complete item IDs,canonical IDs/publication and returned occurrences. Missing or ambiguous publication linkage is not invented.

## Offline reproduction

Node.js24 was used. From the repository root in PowerShell;these commands make no provider request:

~~~powershell
node .\research\experiments\german-verbs-unseen-evaluation-v1\analyze.mjs
node .\research\experiments\german-verbs-unseen-evaluation-v1\analyze-interruption.mjs verify
node --test .\research\experiments\german-verbs-unseen-evaluation-v1\analyze.test.mjs .\research\experiments\german-verbs-unseen-evaluation-v1\preflight.test.mjs .\research\experiments\german-verbs-unseen-evaluation-v1\interruption.test.mjs
~~~

analyze.mjs reproduces final JSON/CSV using preserved local input and complete judgments. It rejects missing/stale item values. Initial-interruption verification targets its isolated derived outputs;it never writes over the final analysis. Tests check denominators,unknown financial exposure,source-note binding,syncretic forms and byte-for-byte deterministic analysis.

To rebuild the content-only assessment inventory from original evidence:

~~~powershell
node .\research\experiments\german-verbs-unseen-evaluation-v1\prepare-assessment.mjs .\research\experiments\german-verbs-unseen-evaluation-v1\observations\continuation-20261214-d60cce44\export\run.json .\research\experiments\german-verbs-unseen-evaluation-v1\observations\continuation-20261214-d60cce44\assessment-context.json .\research\experiments\german-verbs-unseen-evaluation-v1\observations\continuation-20261214-d60cce44\journals\wire-evidence-v1 .\research\experiments\german-verbs-unseen-evaluation-v1\assessment
~~~

Keep registry.json to retain stable item IDs. Do not silently regenerate linguistic judgments or change the reference after observing output.

## SVG and PNG figures

Standard plotting tools are pinned to Vega6.4.2 and resvg-wasm2.6.2 in temporary storage;no project package/dependency was installed or upgraded. Font files are read locally and are not redistributed. The renderer explicitly supplies Arial,Arial Bold and Arial Italic buffers from C:/Windows/Fonts to WebAssembly;using only loadSystemFonts did not render text and was corrected before the final figures.

~~~powershell
$plotTools = Join-Path $env:TEMP 'lexiloop-test03-plot-tools'
New-Item -ItemType Directory -Path $plotTools -Force
Invoke-WebRequest 'https://cdn.jsdelivr.net/npm/vega@6.4.2/build/vega.min.js' -OutFile (Join-Path $plotTools 'vega.cjs')
Invoke-WebRequest 'https://cdn.jsdelivr.net/npm/@resvg/resvg-wasm@2.6.2/index.js' -OutFile (Join-Path $plotTools 'resvg.cjs')
Invoke-WebRequest 'https://cdn.jsdelivr.net/npm/@resvg/resvg-wasm@2.6.2/index_bg.wasm' -OutFile (Join-Path $plotTools 'resvg.wasm')
node .\research\experiments\german-verbs-unseen-evaluation-v1\render-figures.mjs .\research\experiments\german-verbs-unseen-evaluation-v1 (Join-Path $plotTools 'vega.cjs') (Join-Path $plotTools 'resvg.cjs') (Join-Path $plotTools 'resvg.wasm')
~~~

The download is only needed when the pinned tools are absent;analysis itself is offline. Preserve normal TLS validation. Renderer sources/licensing: https://github.com/vega/vega and https://github.com/yisibl/resvg-js. Ten adjacent .spec.json/.svg/.png sets identify units,N,denominators and limitations. Byte-identical PNG reproduction assumes the same font files and renderer versions. Figure09 is a model,not an observed reuse trajectory. Figure10 is descriptive across different historical samples and does not pool them.

## Provider-free build and fixture checks

The preparation report records a passing research build and189 passing .NET tests,0 failures and8 unrelated opt-in skips. Three guarded current PostgreSQL tests were included. Final analysis/preflight/interruption tests pass26/26. Historical command failures and their corrections remain in the mandatory report.

~~~powershell
dotnet build .\research\LexiLoop.Research.slnx --no-restore -p:CopyLocalLockFileAssemblies=true -p:OutDir='<private-absolute-build-directory>\'
dotnet '<private-absolute-build-directory>\LexiLoop.DictionaryEvaluation.dll' benchmark-validate .\research\experiments\german-verbs-unseen-evaluation-v1\plan.json
dotnet vstest '<private-absolute-build-directory>\LexiLoop.Research.Tests.dll'
~~~

A shared external OutDir needs CopyLocalLockFileAssemblies=true. Optional database checks must use only an explicitly approved disposable cluster. These instructions do not authorize a new database or live provider action. No application migration deployment occurs.

The existing collect-postflight.mjs and collect-assessment-context.mjs require an original run,disabled target template and a new output file. They guard loopback port55480,user lexiloop_test,exact temporary data directory and random research database names. They do not use the spending fields of the template. The preserved extracts suffice for offline reproduction;the task-owned server was stopped after verification and databases retained.

## Source boundaries and continuation

The v1/v2/v3 measurement captures remain unchanged under research/freezes/. The505-file v3 inventory matched after measurement,before later analysis edits. The four captured files README.md,INTERRUPTION.md,analyze-interruption.mjs and interruption.test.mjs were subsequently changed only to isolate historical derived paths;the original source remains in the immutable capture. Runtime code,compiled measured assemblies and the eleven registered scientific inputs remain unchanged.

The actual continuation used a private finite one-shot grant,USD10 aggregate and four-hour validity,against the Test03 disposable target. Its authorization metadata is public;credentials and live grant files are not. Existing approvals are consumed/expired. Never execute approval-template.disabled.json as a spend grant,never retry the unknown call,never count unstarted placeholders as executed,and never automatically launch another experiment.

No protected project document,product behavior,model,prompt,reasoning,threshold,.env,application schema or application database was changed. No commit,push,ZIP or file hash was created.
