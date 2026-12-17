# Test03 consolidated analysis reproduction,version2

This directory is an analytical union of separate measured batches. Existing original observations,assessments,figures and freezes remain unchanged. No paid call is required to reproduce this analysis. Original schedule orders and measured source run identities are retained;the analytical view explicitly is not a measured run.

## Frozen measurement boundary

The original scientific inputs remain at the experiment root. The current measurement source capture is ../continuation-165-v1/source-freeze.json,with509 exact-content inputs. The old505-file source capture remains historical evidence. Models,reasoning,prompts,validation,token limits,context packing,fixtures and schedule were not optimized for this continuation. New analysis helpers are outside measurement inputs.

## Offline reproduction

From the repository root:
```powershell
node ./research/experiments/german-verbs-unseen-evaluation-v1/continuation-165-v1/prepare-selection.mjs verify
node ./research/experiments/german-verbs-unseen-evaluation-v1/continuation-165-v1/freeze-inputs.mjs verify
node ./research/experiments/german-verbs-unseen-evaluation-v1/continuation-165-v1/reconcile-execution.mjs
node ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/consolidate.mjs
node ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/prepare-assessment.mjs ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/combined-view.json ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/combined-assessment-context.json ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/inputs.json ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/assessment
node ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/materialize-judgments.mjs
node ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/analyze.mjs ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2
node ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/archive-unavailable-attempts.mjs
node ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/write-results.mjs
```

The supplied assessment registry stabilizes item identities across reproduction. Judgment materialization requires exact equality of kind and complete binding value. It fails closed for unreviewed content;it does not generate or infer new linguistic judgments. Reviewed-bindings and historical judgments are immutable inputs to reproduction;source rechecks supplement interpretations without changing reference coverage denominators.

## Figure reproduction

Renderer versions:Vega6.4.2 and resvgWasm2.6.2. The current-machine pinned files are external temporary tools,not new product dependencies. Arial regular,bold and italic font buffers are read locally from Windows Fonts and are not redistributed. The renderer writes ten SVGs,ten PNGs and ten specifications plus an inventory.
```powershell
node ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/render-figures.mjs ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2 C:/Users/ehsan/AppData/Local/Temp/lexiloop-unseen-test03-20261214-So45O4/vega-6.4.2.cjs C:/Users/ehsan/AppData/Local/Temp/lexiloop-unseen-test03-20261214-So45O4/resvg-2.6.2.cjs C:/Users/ehsan/AppData/Local/Temp/lexiloop-unseen-test03-20261214-So45O4/resvg-2.6.2.wasm
node ./research/experiments/german-verbs-unseen-evaluation-v1/consolidated-v2/verify-results.mjs
```

The verify-reproduction.mjs command accepts the same three pinned renderer paths and reruns the offline pipeline,then compares all78 derived file bytes (including31 figure artifacts). Reproduction compares complete bytes before/after,without calculating file hashes. Provider observations and database snapshots are not regenerated. The analysis and figure evidence are deterministic for the supplied archive,registry,judgments and pinned renderer/font environment.

## Paid measurement is not offline reproduction

The recorded approval is consumed and must not be reused. Future provider execution requires a fresh explicit budget,duration,target and original-slot authorization. Never rerun historical failed/unknown operations or create replacements for the14 unavailable outcomes. The disabled approval template is intentionally nonspendable. The permitted native execution context uses normal TLS and the installed NuGet additional probing path;no TLS validation bypass or provider retry was added.

## Verification limits

The14 unavailable application outcomes remain missing. Known usage/rate expenditure is not an invoice;unknown billing remains unresolved. Source-based agent assessment is not human-expert gold. See RESULTS.md,limitations.md,execution-reconciliation.json,verification.json and the mandatory task report.
