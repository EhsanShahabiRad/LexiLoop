# AGENTS.md — LexiLoop

## Purpose

This file contains permanent execution rules for Codex when working in the LexiLoop repository. It is not a product specification, architecture reference, roadmap, development log, or database schema.

Project decisions and current status belong in the canonical project documents listed below.

## Required Reading

Before making repository changes, read these files completely if they exist:

```text
Documents/01_LexiLoop_Product_Vision.md
Documents/02_LexiLoop_Technical_Architecture.md
Documents/03_LexiLoop_Development_Workflow.md
Documents/04_LexiLoop_Active_Development_Log.md
Documents/05_LexiLoop_Database_Schema.dbml
Documents/06_LexiLoop_AI_Dictionary_Specification.md
```

Use them according to their roles:

- Product Vision defines product scope and intent.
- Technical Architecture defines system design and permanent technical decisions.
- Development Workflow defines the project development process.
- Active Development Log defines current implementation status and priorities.
- Database Schema defines the exact database contract.
- AI Dictionary Specification defines learner-centered AI dictionary behavior, provider-neutral contracts, enrichment stages, quality rules, and part-of-speech completeness profiles.

If canonical sources conflict, use the user's explicit approved decisions to determine the intended behavior. Correct unambiguous mismatches within the authorized scope under "Documentation and Implementation Together", record the resolution, and continue. Do not invent a product, architecture, schema, or data decision. Ask the user only when a necessary decision is not already authorized or its intended outcome is genuinely ambiguous; pause only the affected work and continue independent work.

## Protected Project Files

The seven canonical project files are this `AGENTS.md` file and the six canonical project documents listed above. They remain controlled sources of truth and must be changed only within an authorized task.

Codex may update the six canonical project documents during an implementation task when those updates are necessary to keep the approved design, implementation, schema, workflow, and status consistent. A separate documentation-only task or repeated confirmation is not required for those in-scope updates.

Before updating canonical documents, read all of them completely, preserve their Library identities and version history, modify only the documents required for consistency, and perform a cross-document consistency check. Do not regenerate, rename, move, or delete canonical project files unless the user explicitly requests that action.

An explicitly requested documentation-only synchronization task remains documentation-only: it must not modify source code, migrations, database data, importer behavior, dependencies, credentials, or runtime configuration.

AGENTS.md itself may be updated only when the user explicitly requests a governance-rule change. Permission to synchronize project documents does not authorize incidental governance changes.

## Documentation and Implementation Together

An authorized implementation task includes the canonical documentation updates necessary to keep that implementation consistent. Codex may update the affected canonical documents, source code, tests, and, when the task explicitly requires a database change, DBML, EF configurations, migrations, and snapshots within the same task.

Before editing, read the required documents, inspect the working tree, identify pre-existing changes, and define the smallest required file set. Align the governing design and schema contract with the user's approved decisions before making dependent implementation changes. Update implementation status and verification claims afterward using actual results; distinguish approved design, implemented code, applied migrations, and verified runtime behavior.

When implementation reveals an incomplete, outdated, or inconsistent document and the resolution is unambiguous within the approved scope, correct the affected document, record the mismatch and resolution in the mandatory report, and continue implementation. Do not abandon or revert in-scope progress solely because a related document needs synchronization.

Ask for clarification only when resolution requires a new product, architecture, schema, or data decision that is not already authorized, or when the intended outcome cannot be determined. Explain the unresolved decision, pause only the dependent work, and continue independent authorized work. Do not request approval again for decisions or actions already authorized in the session.

For repository task execution, these governance rules control whether documentation and implementation may be combined. Older workflow text or historical documentation-only handoff statements in canonical documents do not, by themselves, require splitting a newly authorized combined task; synchronize current workflow text when it is relevant to that task. Substantive product, architecture, data, and provider contracts remain binding unless their revision is authorized.

Combining documentation and implementation does not expand the requested feature scope, authorize unrelated cleanup or destructive actions, or supply missing authorization for database deployment or live provider actions. Preserve the existing rules for user data, credentials, migration review, verification, and Git.

Before finishing, verify cross-document and implementation consistency, inspect the complete task diff, run applicable checks, preserve unrelated work, and create one complete mandatory task report covering both documentation and implementation changes.

## Task Scope and Preflight

Before changing files:

1. Read the required project documents.
2. Inspect `git status`, staged changes, unstaged changes, and untracked files.
3. Identify changes that existed before the task.
4. Define the smallest file set required by the user's request.
5. Check for relevant repository instructions in the affected directories.

During the task:

- Preserve all unrelated user changes.
- Do not overwrite or revert changes that were not created by the task.
- Do not expand the task into unrelated refactoring, cleanup, formatting, dependency updates, or feature work.
- Do not fix unrelated problems automatically. Record them in the task report.
- Do not perform destructive actions unless the user explicitly requested the exact action and target.
- Do not reset or recreate a database unless the user explicitly requested it and the data-safety conditions have been verified.
- Do not fabricate command output, test results, schema counts, or verification evidence.
- If required evidence is unavailable, state the limitation exactly.

Before finishing:

1. Inspect `git status` and the complete diff again.
2. Confirm that only in-scope files changed.
3. Confirm that unrelated user changes remain intact.
4. Run all applicable verification.
5. Create and validate the mandatory task report.

## Architecture Rules

LexiLoop uses Clean Architecture.

Projects:

```text
LexiLoop.Domain
LexiLoop.Application
LexiLoop.Infrastructure
LexiLoop.Api
```

Dependency direction:

```text
Api -> Application -> Domain
Infrastructure -> Application -> Domain
Domain -> no project dependencies
```

Rules:

- Do not reference Infrastructure from Domain or Application.
- Do not put EF Core attributes, DbContext logic, HTTP concerns, or provider code in Domain.
- Do not put business logic or direct DbContext access in controllers.
- Keep controllers thin.
- Put use-case orchestration and interfaces in Application.
- Put persistence and provider-specific implementations in Infrastructure.
- Keep API contracts separate from persistence entities.

## Coding Rules

- Use C# nullable reference types correctly.
- Prefer explicit domain methods over unrestricted public setters.
- Use `Guid` IDs for main entities.
- Use UTC timestamps.
- Preserve existing naming and organization conventions.
- Avoid premature abstractions.
- Remove placeholder files only when their replacement is part of the requested task.
- Do not add new packages without a task-specific need.
- Do not leave dead code, unused registrations, or obsolete tests created by the task.
- Do not add Persian text to source code, code comments, migrations, generated code, or task reports.
- User-facing Persian localization content may be changed only when the task explicitly concerns localization.

## Domain Invariants

- Dictionary data is shared across users.
- User learning data is personal.
- The canonical dictionary model is `Word -> WordLexeme -> WordSense -> SenseTranslation`.
- `Word` owns orthographic identity and search text.
- `WordLexeme` owns part of speech, lexical entry kind, forms, grammar profiles, pronunciations, and lexeme-level metadata.
- `WordSense` belongs to a `WordLexeme` and does not directly own `word_id` or `part_of_speech_id`.
- `SenseTranslation` represents one translation or gloss of a sense in a target language.
- `DictionarySource` preserves dictionary provenance.
- `LexicalRelation.SourceSenseId` is a local UUID relationship to `WordSense`; it is not an external source identifier.
- Do not create language-specific dictionary tables. Shared tables must be separated by `language_id`.
- `UserMeaning` stores the user's saved `SenseTranslation` and owns learning state.
- Collections are generic reusable lists.
- Learning state must not be stored in `CollectionItem`.
- A new `UserLanguagePair` receives a default system collection named `Leitner`.
- A `SenseTranslation` saved as `UserMeaning` must match the source and target languages of its `UserLanguagePair`.
- A `CollectionItem` and its `UserMeaning` must belong to the same language pair.
- Dictionary resolution is PostgreSQL-first. An approved AI dictionary provider may be invoked for missing usable canonical core data, for a separately approved eligibility-based background core-coverage assessment of an existing owner, or for a separately approved eligibility-based background query-discovery operation under its versioned bounded policy. A canonical hit alone never authorizes an unconditional provider call. Fresh current-context owner assessment and query-discovery state must be reused independently, and usable canonical data must return without waiting for either background operation.
- AI-generated dictionary candidates must be validated, normalized, deduplicated, attributed, persisted atomically, and re-read from PostgreSQL before they are returned.
- AI-assisted dictionary resolution must not create personal vocabulary or learning state implicitly, and failures must not leave partial canonical rows.

## Database Rules

- PostgreSQL is the target database.
- EF Core is the ORM.
- Use `uuid` for main identifiers.
- Keep Domain models, EF Core configurations, migrations, model snapshots, tests, and the protected DBML schema aligned.
- When implementation and DBML differ, resolve an unambiguous in-scope mismatch using the user's approved decisions and the combined-task rules above. Align DBML, Domain models, EF configurations, migrations, snapshots, and tests before accepting the schema change. If a necessary schema or data decision is not authorized or remains ambiguous, pause only the dependent schema work and report the unresolved decision.
- Production seed data is limited to the approved active languages and part-of-speech reference rows defined by the current schema and migration.
- Do not seed user, lexical, collection, review, or generated feature data.
- Do not create or rewrite migrations unless the task explicitly requires a database change.
- Inspect generated migrations and snapshots before accepting them.
- Do not commit local database dumps, credentials, or disposable verification data.

## Frontend Rules

- Keep API calls in the frontend API client layer.
- Keep feature state in feature-specific hooks or modules where practical.
- Keep `App.tsx` focused on composition and orchestration.
- Avoid unnecessary global state libraries.
- Use translation keys for visible UI text.
- Keep UI language independent from the active learning language pair.
- Do not translate dynamic API data or user-created content in the frontend.
- Preserve RTL behavior for Arabic and Persian.
- Prefer existing semantic theme tokens over hardcoded visual values.

## Provider Boundaries

- Controllers must not call external providers directly.
- Define provider abstractions in Application.
- Implement provider-specific behavior in Infrastructure.
- Keep AI dictionary resolution, AI exercise generation, audio generation, file storage, authentication, and other provider integrations as separate concerns.
- OpenAI is an Infrastructure implementation behind an Application abstraction; Domain and Application must not depend on provider-specific response models or SDKs.
- Provider credentials remain backend-only, and automated tests must use a fake provider rather than require live external access.
- Runtime dictionary resolution must remain PostgreSQL-first and follow the canonical documents' distinct boundaries for missing-core generation, eligibility-based owner core-coverage assessment and separately approved eligibility-based query discovery. Those approvals do not activate a provider, authorize automatic corrections, broaden approved language/POS scope or waive provider, cost, safety and evaluation gates.

## Verification

Run verification that matches the affected scope.

Backend changes:

```powershell
dotnet build .\backend\LexiLoop.slnx
dotnet test .\backend\LexiLoop.slnx
```

Frontend changes:

```powershell
cd frontend
npm run build
```

Database changes must also include the applicable EF Core migration verification and a safe schema check against an approved database target.

API behavior changes require relevant automated tests and, when practical, endpoint verification.

For every command, record:

- the exact command;
- whether it passed or failed;
- relevant warnings and counts;
- the exact reason when it could not run.

A task is not verified merely because files compile visually or a diff looks correct.

## Mandatory Task Report

Every Codex implementation task that creates, modifies, deletes, renames, moves, or regenerates a repository file must create one complete report under:

```text
Documents/Reports/
```

Recommended name:

```text
YYYY-MM-DD_TASK_NAME_Report.md
```

This report requirement applies to Codex repository implementation tasks. ChatGPT discussion, planning, explanation, or document review outside a Codex implementation task must not create a repository report.

Codex may modify the canonical project documents required by an authorized implementation under "Documentation and Implementation Together". The mandatory report must cover those documentation changes as well as implementation changes. Unrelated documentation changes remain outside the task scope.

The report file created for the current task is exempt from documenting itself. A report-only task updates the requested report and does not create a second recursive report.

The report must be complete. A short final-response summary must not replace it.

### Required Report Sections

#### 1. Task Summary

Include:

- request and completed scope;
- intentionally unchanged items;
- incomplete items and blockers;
- risk level;
- affected layers.

#### 2. Files Changed

Give every changed, created, deleted, renamed, moved, or regenerated file its own subsection.

For each file include:

- exact path and change type;
- reason and detailed explanation;
- architecture, runtime, API, database, test, documentation, and compatibility impact as applicable.

For modified files, include every changed region with corresponding before and after content. Use full before and after content for small and medium files.

For created files, include the full file content.

For deleted files, include the full previous content when recoverable, the deletion reason, safety explanation, and replacement status.

For renamed or moved files, include old and new paths, whether content changed, and all applicable before/after content.

Generated migrations, designers, snapshots, generated types, and committed lockfiles are not exempt. Include their generation command when known and all required content.

Documentation, tests, frontend files, and large files are not exempt.

#### 3. Architecture Notes

Include decisions, preserved boundaries, affected invariants, dependency changes, API changes, database changes, runtime changes, assumptions, risks, and tradeoffs.

#### 4. Important Invariants Preserved

Confirm the relevant project invariants that remain unchanged.

#### 5. Architectural Impact

Explain coupling, component boundaries, scalability, technical debt, state ownership, migration impact, API compatibility, and frontend compatibility.

#### 6. Verification

Include every command run, exact results, warnings, failures, unavailable verification, database checks, API checks, and manual checks.

#### 7. Follow-up Recommendations

Include unresolved issues, technical debt, remaining risks, manual checks, and the recommended next task.

### Report Completeness Audit

Before finishing, compare the report against the complete task diff and confirm:

- every in-scope changed file is present;
- every changed region is documented;
- created, deleted, moved, renamed, and generated files have the required content;
- test and documentation impacts are covered;
- unrelated user changes are not attributed to the task;
- verification results are factual;
- secrets are redacted;
- no file hash was calculated or reported.

Do not create a shortened report because a change is large, generated, repetitive, or inconvenient.

## Git, Secrets, and Local Files

- Do not commit or push changes.
- Do not calculate or report file hashes unless the user changes this permanent rule in `AGENTS.md` outside the Codex workflow.
- Never expose or include actual secrets, API keys, passwords, tokens, private connection strings, or `.env` values.
- Replace sensitive report content with `[REDACTED_SECRET]`.
- Do not commit or intentionally include `.env`, `bin/`, `obj/`, `node_modules/`, generated private audio, generated private PDFs, local database dumps, or local-only credentials.
- Do not delete or rewrite Git history.
- Do not discard unrelated user changes.
- Do not use destructive Git commands.
