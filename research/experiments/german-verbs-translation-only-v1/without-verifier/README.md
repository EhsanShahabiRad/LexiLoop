# Test04A completed: translation-only generation without verifier

All80 observations completed. Known calculated API expenditure:USD0.0788300;unknown reservation:USD0. See [DISCUSSION.md](DISCUSSION.md) for the full scientific interpretation,[RESULTS.md](RESULTS.md) for generated metrics,and [analysis.json](analysis.json) for exact values. Source-based linguistic judgments are frozen;no Test04B was executed.

## Evidence and boundaries

- Original run:[observations/f4429e95-3eb5-4ca5-9734-306a94cd6810/run.json](observations/f4429e95-3eb5-4ca5-9734-306a94cd6810/run.json),with804 original request/response/checkpoint/accounting files preserved byte-for-byte.
- Frozen measurement inputs:[source-freeze.json](source-freeze.json),528 exact-content entries. The10 prepared producer/paired-verifier contract inputs predate paid output.
- Actual existing-verb DB calibration:100successful measured retrievals and10warmups;fixed median14.36975ms. Reused unchanged. Do not repeat calibration or access the application DB again for this task.
- Original20verbs and40query identities;80 independent generations. Query mapping is simulated,not an actual DB-resolution measurement for these verbs.
- Raw versus usable quality and coverage are separate:[quality-summary.csv](quality-summary.csv),[coverage-scope-summary.csv](coverage-scope-summary.csv),[availability-summary.csv](availability-summary.csv),[denominator-audit.json](denominator-audit.json). Usability is structural,not linguistic acceptance.
- Independent325-binding judgments:[linguistic-judgments.freeze.json](linguistic-judgments.freeze.json). Sources and explicit decisions are under assessment/. Manual-review flags are retained;this is not human-expert gold.
- Seven reproducible SVG/PNG/spec figures:[figures/inventory.json](figures/inventory.json).
- Historical matching retains78 recorded cells and2 missing cells per prior architecture. Responsibilities and original assessment context differ;no causal/equivalence claim.

The finite USD5/four-hour grant was explicitly activated2026-12-15T11:29:02.179Z. The single authorized run ended2026-12-15T11:37:21.5731423Z. No failed/unknown call was retried,no unused authorization is repurposed,and no paid work remains in Test04A. No product defaults,canonical files,schema,database,dependencies or old experimental evidence changed.

## Offline reproduction only

From the repository root,the following make no provider calls and open no database connection:

```powershell
node ./research/experiments/german-verbs-translation-only-v1/without-verifier/freeze-inputs.mjs verify
node ./research/experiments/german-verbs-translation-only-v1/without-verifier/verify-execution.mjs ./research/experiments/german-verbs-translation-only-v1/without-verifier/observations/f4429e95-3eb5-4ca5-9734-306a94cd6810
node ./research/experiments/german-verbs-translation-only-v1/without-verifier/reproduce.mjs ./research/experiments/german-verbs-translation-only-v1/without-verifier/observations/f4429e95-3eb5-4ca5-9734-306a94cd6810/run.json ./research/experiments/german-verbs-translation-only-v1/without-verifier/linguistic-judgments.freeze.json ./research/experiments/german-verbs-translation-only-v1/without-verifier <vega-6.4.2.cjs> <resvg-2.6.2.cjs> <resvg-2.6.2.wasm>
```

Pinned rendering tools already present on this machine are in C:/Users/ehsan/AppData/Local/Temp/lexiloop-unseen-test03-20261214-So45O4/. Use Vega6.4.2,resvg2.6.2 and local Arial regular/bold/italic buffers for identical bytes. No product package is installed. The completed reproduction compares41 derived files,including all22 figure artifacts,with no hashes. Different analysis inputs require a new versioned output directory;original evidence and frozen judgments must remain intact.

Provider-free research compilation/tests use research/LexiLoop.Research.slnx. This task built/tested isolated output recorded in the mandatory report:212passed,0failed,11opt-in skips. Full product/frontend regression and new database checks are outside this research-only change and were not claimed as executed.

## Stop condition

Test04A is complete. Do not rerun paid generation,repeat calibration or execute Test04B. A future paired Test04B requires separate explicit authorization and the already frozen prompt/profile/filtering contract. It must use these exact candidate IDs/original strings and must never receive the independent judgments or reference answers.
