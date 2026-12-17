# LexiLoop thesis evaluation workspace

This optional workspace owns Phase 3 evaluation tools (#20–30). It is separate
from the application and its normal build/test solution. Phase 4 learning is
outside this extraction.

## Projects and dependency direction

- `src/LexiLoop.Research.Evaluation`: existing reference readers, scoring,
  measurement, snapshots, approval journals and evaluation-only policies.
- `tools/LexiLoop.DictionaryEvaluation`: the existing explicit command-line
  evaluator and isolated pilot host.
- `tests/LexiLoop.Research.Tests`: evaluation tests and historical reference
  fixtures. Three fake/database test-support sources are linked from backend
  tests; the backend does not reference the research test project.

Research may reference the existing backend. The backend runtime, its normal
test projects and frontend do not reference research. Production validation,
provider accounting, provenance, background coordination, authentication,
vocabulary and collections stay in the application.

## Build and test from the repository root

```powershell
dotnet build .\backend\LexiLoop.slnx
dotnet test .\backend\LexiLoop.slnx

dotnet build .\research\LexiLoop.Research.slnx
dotnet test .\research\LexiLoop.Research.slnx
```

The two suites are independent. Backend test counts decrease because thesis
tests moved; this does not remove their coverage from the research suite.
Research tests use synthetic transports. PostgreSQL cases keep their original
explicit isolated-cluster opt-in and target verification. Do not redirect
these snapshot/database-creation cases to the normal application database.

The existing command syntax is retained at its new project path:

```powershell
dotnet run --project .\research\tools\LexiLoop.DictionaryEvaluation -- preflight <reference.json>
```

`freeze`, `run`, `run-and-serve` and `pilot-serve` retain their existing database,
pricing, approval and lifecycle requirements. They are operator actions, not
part of starting the application or running ordinary unit tests. No live run,
reference freeze, database deployment or quality certification follows from
this extraction.

## Comparative benchmark (Phase 3)

The extracted evaluator retains historical 22/28-table snapshots, reference
versions, single-model approval checks and its existing runner semantics.
Moving it does not make those assumptions current with the latest dictionary
flow. Synthetic fixtures and review drafts remain non-gold evidence.

The current comparative runner implements DB-only, Direct LLM and Hybrid arms,
shared plans and reference facts, current-migration isolated snapshots, cold,
repeated and concurrent requests, timing, call/token/cost accounting, lexical
precision/coverage and JSON/CSV export. It does not execute automatically with
the application. Historical commands and their pinned snapshots remain separate.

Run the free, synthetic end-to-end example from the repository root:

```powershell
dotnet run --project .\research\tools\LexiLoop.DictionaryEvaluation -- benchmark-validate .\research\examples\comparative-demo.json
dotnet run --project .\research\tools\LexiLoop.DictionaryEvaluation -- benchmark-demo .\research\examples\comparative-demo.json .\research\results
```

This example uses neither PostgreSQL nor OpenAI. Its values are test fixtures,
not scientific measurements. See [COMPARATIVE_BENCHMARK.md](COMPARATIVE_BENCHMARK.md)
for the live operator workflow, metrics, reference authoring and limitations.

## Removing the optional workspace later

1. Archive any wanted source-backed references and experimental results.
2. Stop any research CLI/pilot process you explicitly started.
3. Remove the `research/` directory, then run the ordinary backend build/tests.

No application project reference, runtime setting, schema migration or user-data
reset is needed. The read-only backend policy metadata methods and shared test
helpers remain useful independent of this workspace. Production runtime tests
guard against adding a reverse research dependency.

## Source-reviewed pilot preparation

The removable [German verb pilot](experiments/german-verbs-pilot-v1/PROTOCOL.md) contains independent evidence, a frozen comparison plan, a concept rubric, a provider-free PostgreSQL baseline driver and reproducible analysis. Its RESULTS.md distinguishes measured preparation from pending paid comparisons. The experiment driver is included in the research solution only. Run its analysis regressions with `node --test research/experiments/german-verbs-pilot-v1/analyze.test.mjs`. Paid Direct/Hybrid execution retains the separate current-plan budget/expiry/target approval; a DB-only measurement never grants provider access.
