# Comparative dictionary benchmark

This optional Phase 3 tool compares the existing application's dictionary core
with two baselines. It covers German verb owners, English translations and
per-translation definitions, plus infinitive and query-matching atomic forms.
Grammar detail selection, examples, pronunciation, UI, Firebase and personal
learning are outside this experiment boundary. Nothing here is an application
startup dependency. Removing `research/` removes the tools without a production
migration or feature flag.

## The three arms

| Arm | Data source | AI | Persistence |
| --- | --- | --- | --- |
| `db_only` | Current `IDictionaryResolutionStore` | None | Reads its isolated snapshot |
| `direct_llm` | One structured generation after input counting | Frozen Direct profile; no verifier | No dictionary writes; snapshot is not sent to AI |
| `hybrid` | Current PostgreSQL-first operation, worker and verifier | Current mapping/content profiles when eligible | Current atomic persistence, deduplication and PostgreSQL reread |

Direct is a separate baseline, not a bypass inside the application. Its prompt
contains only query and language roles, never expected answers or snapshot data.
It asks for distinct senses and a definition for each English translation.
Schema/shape validation is not linguistic certification. Direct responses distinguish
completed, not_found and uncertain; uncertainty remains a failed observation after
settling known usage and cannot claim a correct negative result. Hybrid retains its
production quality gates, pagination, coalescing and uncertainty rules. The
runner explicitly requests supported continuation pages and reads membership
pages until the current core result is settled or fails. Optional details are
not requested.

Each arm/case/scenario/repetition gets a newly created database containing the
same logical initial snapshot, with all current EF migrations applied. Direct
does not consult this database. Database creation, migration, seed and Hybrid's
dispatch warmup happen before request timing. This is a service-boundary
comparison, not HTTP/browser latency or operating-system disk-cache coldness.

## Plan and reference

`examples/comparative-demo.json` is a complete **synthetic** plan. Copy it to an
ignored local directory to author a real protocol. Choose:

- Stable plan, case, snapshot, evidence and fact IDs.
- Cases with `queryLanguage` `de` or `en`, their logical initial snapshot and
  independently sourced expected facts. Do not copy model outputs into the
  reference during execution.
- Arms, scenarios, repetitions, repeated-request count, concurrent client count
  and per-request timeout. Set a sufficient explicit timeout for a full cold
  reverse lookup; valid bounds are enforced before any database/provider work.
- `referenceStatus`: `synthetic`, `draft` or `source_reviewed`. The last is the
  operator's source-review declaration, not a claim of human gold approval.

Facts use category/key/accepted-values/evidence IDs. Owner keys are
`<normalized lemma>|<variant>`. Variants follow the application:
`simple`, `separable_prefix_stress`, `inseparable_stem_stress`. Definition keys
append `|<normalized English translation>`. Form keys append
`|<type>|<mood>|<tense>|<person>|<number>` with empty strings for null slots.
Reflexive identity belongs in the lemma. Legacy missing identity is exported as
`unknown`; it is not guessed. New snapshot seeds require known identity.
Snapshot definitions have the production 512-character limit. Complete seeded
definitions carry declared synthetic reviewed component state for current public
projection; this does not assert a real AI/human review of fixture data.

One fact may accept equivalent spellings/wordings. Separate required facts
represent distinct required outputs. Matching normalizes Unicode NFC, outer
whitespace and case, then performs one-to-one matching. It is not fuzzy semantic
grading. Include reviewed alternatives for valid wording differences. Optional
facts can credit valid extra outputs without increasing required coverage.
Duplicates and unexpected outputs in scored categories count as errors.
Categories without reference facts are explicitly unscored. `expectedEmpty`
declares a reviewed negative case and cannot contain positive facts.

Snapshots are input state, not references: do not confuse seeded data with
ground truth. Use separate cases for cold, usable-preloaded and incomplete
snapshots; a scenario named `cold` means one measured request on its selected
snapshot, which can deliberately be preloaded. A repeated scenario preserves
the same trial state. A concurrent scenario releases all clients together on
the same trial state. Arms rotate between repetitions to reduce ordering bias.
They never run against each other's mutated dictionary.

## Free validation and demonstration

From the repository root:

```powershell
dotnet run --project .\research\tools\LexiLoop.DictionaryEvaluation -- benchmark-validate .\research\examples\comparative-demo.json
dotnet run --project .\research\tools\LexiLoop.DictionaryEvaluation -- benchmark-demo .\research\examples\comparative-demo.json .\research\results
```

The demonstration has fixed fixture answers independent of expected facts. It
exercises orchestration, scoring and export without a database or network. Its
mode is always `synthetic`, even if the supplied plan claims a reviewed reference.
Do not report demo timing, zero fixture costs or fixture accuracy as results.

## Preparing and executing a real experiment

1. Prepare and independently review a real reference plan. Do not relabel the
   synthetic demo to obtain authorization. A source-reviewed label alone does
   not establish reference quality or exhaustiveness.
2. Configure backend-only OpenAI credentials and mapping/content model profiles
   using existing `.env` or process settings. Custom models require explicit
   prices and reasoning settings. Preparation reads backend `.env` without
   printing it and freezes non-secret profiles; credentials are never exported.
3. Generate a non-authorizing template:

```powershell
dotnet run --project .\research\tools\LexiLoop.DictionaryEvaluation -- benchmark-prepare .\research\local\reviewed-plan.json .\research\artifacts\comparative.approval.json
```

4. Review the embedded plan, Mapping/Content/Direct profiles, exact response
   model IDs, prices, timeout/output bounds, target, total USD budget and UTC
   expiry (at most one day). Direct initially uses Content's profile and may be
   changed explicitly. Set `maximumUsd` to the approved positive total and both
   action permissions to true. A template with zero budget/false permissions
   cannot run.
5. Select a dedicated, already initialized PostgreSQL test cluster. Target host
   and user are fixed to IPv4 loopback and `lexiloop_test`. The approved target
   pins a port from 55479 through 55579 and an absolute data directory under the
   current user's temporary directory, named `lexiloop-benchmark-*/cluster`.
   The historical `lexiloop-flow-pg-20261124/cluster` target on 55479 remains a
   default for compatibility. Actual server user, port and data directory are
   verified before creating any database. Port 5432, arbitrary paths and the
   application connection string are not accepted. The CLI does not initialize,
   reset, repair or drop an existing cluster.
6. Run explicitly:

```powershell
dotnet run --project .\research\tools\LexiLoop.DictionaryEvaluation -- benchmark-run .\research\artifacts\comparative.approval.json .\research\results
```

Approval IDs have a machine-local one-shot lease. An interrupted or failed run
cannot silently reuse its approval with another output directory. Review
existing billing journals before approving a new run; do not retry an uncertain
call automatically. Existing databases and outputs are never reset/overwritten.
Created databases are named `lexiloop_benchmark_<random ID>` and retained for
inspection. Record and archive wanted results before manually removing owned
research resources. A real plan can create many databases and take substantial
time; start with a small reviewed plan and a correspondingly small explicit
budget. Ctrl+C cancels work and exports recorded trials where possible.

## Measurement and export

Each result directory contains:

| File | Contents |
| --- | --- |
| `run.json` | Full plan, protocol/mode, settings/profiles/prompt/schema, UTC times, snapshot IDs/migration IDs, answers, trials, physical calls, quality and aggregates |
| `samples.csv` | One row per request, status/failure, latency, first usable time, cache hit and precision/coverage |
| `calls.csv` | Physical count/generation IDs, model, stage/schema/role and job/count bindings, state, duration, counted tokens, billed tokens, reasoning tokens, reservation and known actual USD |
| `quality.csv` | Per-request/per-category matched, incorrect, required, covered, missing facts and rates |
| `summary.csv` | Per-arm/scenario micro precision/coverage, success/failure, latency mean/P50/P95, calls, tokens/cost and cache rate |

All CSV uses UTF-8, quoted escaped fields, invariant numbers and CRLF. Leading
spreadsheet formulas are escaped. Null means unavailable, not zero. Request
latency is monotonic elapsed milliseconds; percentiles use nearest rank over
successful requests. Setup failures have a zero unmeasured latency and a clear
failure code, excluded from latency aggregates. First usable time is when this
adapter first observes usable results; polling granularity is part of it.

Precision is correct predictions / predictions in scored categories. Coverage
is covered required facts / required facts. Failures with no output preserve
the required denominator and contribute zero covered facts. Negative-case
failures cannot claim exact success. Unscored cases have null quality. Quality
metrics are reference-dependent and are not an automatic linguistic verdict.

Physical calls are charged once at trial level, including shared concurrent
work. Do not sum identical call IDs across request observers. Input-count tokens
are separate from billable generation tokens. Reasoning tokens are already part
of output tokens and are not added again. Hybrid call durations come from its
durable dispatch-to-settlement journal, not a separate provider-only stopwatch.
DB-only has measured zero provider calls/tokens/cost. Direct has one count and
one generation per request; it never uses application caching or a verifier.

All paid arms share an outer 20-request/minute, two-in-flight limit. Hybrid
uses the approved uncapped Development per-owner/query monetary policy while
the finite research allocation remains mandatory. Historical USD0.05 per-owner
and USD0.10 per-query ceilings cannot price every configurable model; token,
rate, quality, provenance and persistence limits remain active. The global USD
ledger includes all arms/repetitions.
Hybrid receives only the remaining allocation, and its durable journal is
reconciled before another trial starts. Direct reserves conservatively before
generation. Valid billed usage settles even when payload validation fails.
Untrustworthy usage or dispatch uncertainty retains its reservation and stops
later paid work. Unknown actual cost/tokens remain null. Cached or unpriced
usage is rejected rather than fabricated. Settled USD is calculated from measured usage and the frozen prices, not an
independent provider invoice. Model support and prices must be
reviewed for the selected provider profile. The structured Responses interface
and usage fields follow the [OpenAI API reference](https://developers.openai.com/api/reference/resources/responses/methods/create).

## Automated verification

```powershell
dotnet test .\research\LexiLoop.Research.slnx
```

Unit tests and CLI demos require no external provider. Real-adapter integration
tests use fake HTTP on a separately selected disposable server:

```powershell
$env:LEXILOOP_BENCHMARK_TEST_PORT='55480'
$env:LEXILOOP_BENCHMARK_TEST_DIRECTORY=Join-Path $env:TEMP 'lexiloop-benchmark-YOUR-TEST-ID\cluster'
dotnet test .\research\LexiLoop.Research.slnx --filter FullyQualifiedName~BenchmarkPostgresTests
```

These variables identify an existing dedicated test cluster; they do not start
one or enable live AI. Historical evaluator tests retain their separate 55479
opt-in. Never point either suite at application data. No scientific repetitions,
real provider evaluation or gold-reference approval is performed by unit tests.
