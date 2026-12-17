# Test 04B: completed paired translation-only verification

Completed80originalpairedobservations on2026-12-15. All798originalcandidateoccurrences and325frozenindependentbindings are reconciled. There were75nonemptylists,5validemptylists and0failures/unstarted/unknownbilling. NewcostUSD0.3861640;historicalgenerationUSD0.0788300;combinedknownUSD0.4649940.

Strict correctness among retained candidates rose from94.2775%to99.5781%,while correct retention was472/659(71.6237%) and commoncoveragefell161/212to127/212. Do not interpret selected-list purity without retention,coverage and cost/time overhead. No independent incorrect candidates existed,so specificity/FPR/error-removal cost are not estimable.

## Evidence and findings

- Original run: observations/a48a20af-5144-4b67-aebc-511bdc3a21d8/run.json.
- Original request/response/accounting/localtiming/checkpoint evidence: the same directory.
- RESULTS.md and paired-comparison.csv: primary all80comparison.
- candidate-lineage.json and verification-review.csv: all798exactcandidateoccurrences.
- decision-matrix.csv and repeated-binding-consistency.csv: occurrence/binding/verb/category matrices and full repeated distributions.
- calculation-verification.json and execution-reconciliation.json: independent arithmetic and receipt/binding reconciliation.
- figures/:14reproducibleSVG/PNGpairs and source specs.
- ../combined-analysis/v1/INTERPRETATION.md: full scientific trade-off and historical qualifications.
- preflight-verification.json: original provider-free preparation;preflight-report.json: fresh approved pre-execution scope.
- source-inputs-freeze.json:954complete-byte source/inputrecords captured before verification.
- The complete mandatory report is Documents/Reports/2026-12-15_Test04B_Translation_Only_With_Verifier_Report.md at the repository root.

## Provider-free reproduction

From the repository root:

~~~powershell
node .\research\experiments\german-verbs-translation-only-v1\with-verifier\freeze-inputs.mjs verify
node .\research\experiments\german-verbs-translation-only-v1\with-verifier\verify-execution.mjs .\research\experiments\german-verbs-translation-only-v1\with-verifier\observations\a48a20af-5144-4b67-aebc-511bdc3a21d8
~~~

Use reproduce.mjs with the originalrun.json,thewith-verifierresultsdirectory,combined-analysis/v1,and the existing pinnedVega6.4.2/resvg2.6.2/WASMassets. It reruns only offline analysis/rendering and compares75completefiles without digests;no API or database call occurs. Exact executed arguments are in the mandatory report. The standalone Test04B.slnx provides provider-free fake-provider tests;use private build artifacts to preserve the checkout.

The strict scientific prompt/profile/schema/filtering and independent judgments were never changed. Fixed database retrieval remains14.36975msfrompriorcalibration;noactualexperimental database access occurred. Combined latency is reconstructed from individual measured stages,not measured application end-to-end latency. The original frozen PROTOCOL describes the historical pre-approval state;STATUS.md records current completion. The disabled approval template remains disabled,and the completed fresh one-use grant must not be reused. No newpaidrun is requested or initiated. StopafterTest04B.
