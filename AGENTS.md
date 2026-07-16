# AGENTS.md — LexiLoop

## Project

LexiLoop is a language-learning application.

Core product:
- dictionary / translation
- saved vocabulary
- collections / lists
- flashcards / Leitner learning
- PDF export
- audio learning later
- AI-generated exercises later

---

## Required Reading Before Any Work

Before implementing changes, read these files if they exist:

```txt
Documents/01_LexiLoop_Product_Vision.md
Documents/02_LexiLoop_Technical_Architecture.md
Documents/03_LexiLoop_Development_Workflow.md
Documents/04_LexiLoop_Active_Development_Log.md
Documents/05_LexiLoop_Database_Schema.dbml
```

Follow the current architecture and priorities described there.

---

## Architecture Rules

LexiLoop uses Clean Architecture.

Projects:

```txt
LexiLoop.Domain
LexiLoop.Application
LexiLoop.Infrastructure
LexiLoop.Api
```

Dependency direction:

```txt
Api -> Application -> Domain
Infrastructure -> Application -> Domain
Domain -> no dependencies
```

Rules:
- Do not reference Infrastructure from Domain or Application.
- Do not put EF Core attributes or DbContext logic in Domain.
- Do not put business logic in controllers.
- Do not access DbContext directly from controllers.
- Keep controllers thin.
- Put use-case logic in Application.
- Put provider-specific code in Infrastructure.

---

## Coding Rules

- Use C# nullable reference types properly.
- Prefer explicit domain methods over public setters.
- Use Guid IDs for main entities.
- Use UTC timestamps.
- Keep naming consistent with existing project names.
- Avoid premature abstractions, but do not violate Clean Architecture.
- Remove placeholder `Class1.cs` files when real structure is added.

---

## Mandatory Task Report

A task report is mandatory whenever a task changes, creates, deletes, renames, moves, or regenerates **any** project file.

This rule applies to every task size:
- tiny fixes
- refactors
- documentation-only changes
- generated migrations
- frontend-only changes
- backend-only changes
- configuration/workflow changes
- test-only changes
- report-only changes

No file-size exception is allowed.
Do not skip full report details because a file is large.
Do not summarize a changed file only because it is generated, long, repetitive, or inconvenient.
The report must be complete enough that the user can send only the report to ChatGPT for architecture/code review without re-sending the whole project.

Reports must be created under:

```txt
Documents/Reports/
```

Recommended naming:

```txt
YYYY-MM-DD_TASK_NAME_Report.md
```

### Required Report Structure

#### 1. Task Summary

Include:

- what was requested
- what was completed
- what was intentionally not changed
- risk level:
  - low
  - medium
  - high
- affected layers:
  - Domain
  - Application
  - Infrastructure
  - API
  - Frontend
  - Database
  - Documentation
  - Workflow
  - DevOps

#### 2. Files Changed

For **every** changed file include:

- file path
- change type:
  - created
  - modified
  - renamed
  - moved
  - deleted
  - regenerated
- reason for the change
- detailed explanation of the change
- whether the change affects architecture, behavior, API contracts, database schema, tests, or only formatting/docs

Do not group files in a way that hides details.
Every changed file must have its own subsection.

Example of what is **not enough**:

```txt
Created domain entities:
- WordSense.cs
- SenseTranslation.cs
```

Required approach:

```txt
### backend/src/.../WordSense.cs
- Change type: created
- Reason: ...
- Full file content: ...
- Explanation: ...

### backend/src/.../SenseTranslation.cs
- Change type: created
- Reason: ...
- Full file content: ...
- Explanation: ...
```

##### Modified files

For every modified file, include:

1. the relevant **before** code/content from the previous version
2. the relevant **after** code/content from the new version
3. every changed section, not only one example snippet
4. exact explanation of what changed
5. exact explanation of why it changed

If a modified file had many separate changes, include before/after blocks for every changed section.
Do not write only "updated mappings" or "updated DTOs" without showing the actual changed code.

For small and medium modified files, include the full before and full after file content.
For large modified files, include the full before and full after content for all changed regions, plus enough surrounding context to understand the file.
Do not omit changed regions because the file is large.

##### Newly created files

For every newly created file, include the full file content in the report.
This applies even when the file is large.

##### Deleted files

For every deleted file, include:

- the deleted file path
- the reason for deletion
- the full deleted file content when available
- why deletion is safe
- what replaced it, if anything

##### Renamed or moved files

For every renamed or moved file, include:

- old path
- new path
- whether content changed
- if content changed, include before/after content exactly like a modified file
- if content did not change, explicitly say content was unchanged

##### Generated files

Generated files are not exempt.
If a generated file is intentionally committed, its changes must be reported.
This includes, but is not limited to:

- EF Core migration `.cs` files
- EF Core migration `.Designer.cs` files
- EF Core model snapshots
- generated client/types files if they are committed
- lockfiles such as `package-lock.json` if they are intentionally changed

For generated files, include:

- why the file changed
- whether it was generated by a command
- the command that generated it, if known
- the full generated file content for newly created generated files
- before/after changed sections for modified generated files

Do not skip generated file content only because it is long.

##### Documentation files

Documentation files are not exempt.
For every changed documentation file, include before/after sections or full file content depending on the amount of change.

##### Test files

Test files are not exempt.
For every changed test file, include before/after test code and explain which behavior the test now verifies.

##### Frontend files

Frontend files are not exempt.
For every changed TypeScript, TSX, CSS, JSON, or config file, include before/after content for all changed sections and explain behavior/UI/API impact.

#### 3. Architecture Notes

Include:

- architectural decisions
- preserved boundaries
- invariants or domain rules affected
- risks/tradeoffs/assumptions
- whether any dependency direction changed
- whether API contracts changed
- whether database schema changed
- whether runtime behavior changed

#### 4. Important Invariants Preserved

List domain and architecture rules that remain unchanged.

Examples:
- `UserMeaning` still owns learning state
- shared dictionary data remains reusable
- `SenseTranslation` source/target language compatibility preserved
- language pair isolation preserved
- controllers remain thin
- provider-specific logic remains in Infrastructure
- runtime dictionary lookup reads LexiLoop database tables, not raw dataset files

#### 5. Architectural Impact

Explain:

- reduced or increased coupling
- improved or worsened component boundaries
- improved or worsened scalability
- reduced or increased technical debt
- state ownership impact
- data migration impact
- API compatibility impact
- frontend compatibility impact
- any negative or neutral impact worth noting

#### 6. Verification

Include:

- commands run
- build results
- test results
- frontend verification if relevant
- database migration verification if relevant
- manual verification notes
- failed commands and exact failure reason
- verification not run and exact reason why

Required commands before considering work complete:

```powershell
dotnet build .\backend\LexiLoop.slnx
dotnet test .\backend\LexiLoop.slnx
```

If frontend changed, also run:

```powershell
cd frontend
npm run build
```

If database schema/migrations changed, also verify migration behavior and document exactly what was run.

#### 7. Follow-up Recommendations

Include:

- anything that should be reviewed
- technical debt
- recommended next steps
- known limitations
- risks that remain
- manual checks the user should perform before commit

### Strict Report Rules

- A report must be produced for every task that changes files.
- A report-only task must also update/create a report if it changes a report file.
- No changed file may be omitted from the report.
- No changed section may be omitted from before/after reporting.
- No large-file exception is allowed.
- No generated-file exception is allowed.
- No documentation-file exception is allowed.
- No test-file exception is allowed.
- No frontend-file exception is allowed.
- Do not write vague summaries when code/content changed.
- Do not say "updated the service" without showing what changed.
- Do not say "created the entity" without including the created file content.
- Do not say "migration updated schema" without showing the migration content or changed sections.
- Do not rely on `git diff` existing elsewhere; the report itself must contain the reviewable details.

### Safety Rules For Report Content

The completeness rule does not permit exposing secrets.
Never include actual secret values, API keys, passwords, tokens, private connection strings, or `.env` values in a report.

If a changed file contains secrets or local credentials:
- do not include the secret value
- replace the secret value with `[REDACTED_SECRET]`
- explicitly state that a secret was redacted
- explain why the file should not be committed

Never include generated build artifacts or dependency folders unless they are intentionally committed project files.
Do not include `node_modules`, `bin`, `obj`, `dist`, generated audio files, generated PDF files, or local-only private files.

---

## Domain Rules

Important product/domain rules:

- Dictionary data is shared.
- User learning data is personal.
- The target dictionary model is `Word -> WordSense -> SenseTranslation`.
- External datasets are import sources only; runtime lookup must read from LexiLoop database tables.
- Do not create language-specific runtime tables such as `GermanWords`, `EnglishWords`, or `ItalianWords`. Use shared tables separated by `language_id`.
- `WordSense` represents a source-language sense and must not belong to a target language.
- `SenseTranslation` represents a translation/gloss of one sense into one target language.
- `UserMeaning` stores the user's saved `SenseTranslation` and learning state.
- Collections are generic reusable lists.
- Collections should support flashcards, PDF export, audio, and AI exercises.
- Learning state must not be stored in `CollectionItem`.
- When a `UserLanguagePair` is created, create a default system collection named `Leitner`.
- A `SenseTranslation` must match the source and target languages of the related `UserLanguagePair`.
- A `CollectionItem` must belong to the same language pair as its `UserMeaning`.

---


## Dictionary Dataset and Import Rules

External dictionary datasets such as Kaikki/Wiktextract, Ding, FreeDict, Wiktionary dumps, or future provider exports are allowed only as import sources.

Rules:
- Do not parse raw dataset files at runtime.
- Do not make API lookup depend on external dataset files.
- Do not put dataset-specific parsing in controllers or frontend components.
- Convert external data through dataset-specific adapters into LexiLoop's canonical model.
- Store extracted dictionary data in LexiLoop database tables.
- Track source metadata with dictionary source/import batch records when implemented.
- Keep source/license/attribution information out of secrets and inside safe metadata fields.
- Runtime dictionary lookup is database-only before dataset import work; Google Translate or any external provider must not be used as a runtime fallback unless a future task explicitly reintroduces that strategy.

Canonical target model:

```txt
Word
  -> WordSense
      -> SenseTranslation
```

Flexible grammar rule:
- Use generic word forms and grammar profiles for articles, gender, plural forms, conjugations, tense, mood, person, number, case, degree, and language-specific feature metadata.
- Do not create separate grammar/conjugation tables for each language unless explicitly approved later.

---

## Database Rules

- PostgreSQL is the target database.
- EF Core is the ORM.
- Use uuid for main IDs.
- Keep DBML and EF model aligned.
- Do not commit local secrets.
- Do not commit generated files unless they are intended migrations.

---

## Feature Priority

Current implementation state:

- Project cleanup and documentation: completed.
- Domain, Application, Infrastructure, and API foundations: completed.
- Languages and language pairs: completed.
- Dictionary, user vocabulary, and collections MVP foundations: completed.
- Final DBML-aligned sense-based database schema: completed for the pre-import stage.
- Clean initial migration `InitialSenseBasedSchema`: expected current migration baseline.
- Frontend MVP / web app shell: in progress.
- Dataset import: next backend priority.
- Authentication, flashcards, PDF, audio, and AI: planned later.

Recommended implementation order from this point:

1. Verify/commit the final sense-based schema foundation.
2. Create a small dataset import spike into the existing `Word -> WordSense -> SenseTranslation` schema.
3. Keep runtime dictionary lookup database-only.
4. Redesign the Dictionary experience only after real imported multi-sense data exists.
5. Continue RTL and mobile-responsive frontend refinement during product UI work.
6. Decide and implement Firebase Authentication.
7. Replace the fake/development current-user provider.
8. Implement Flashcards / Leitner Review Foundation.
9. Implement PDF export.
10. Implement AudioAsset foundation and TTS provider integration.
11. Implement AI exercise generation.

Do not start audio or AI features before the core vocabulary, collections, import, and learning flow are stable.

## Verification

Before considering work complete:

```powershell
dotnet build .\backend\LexiLoop.slnx
dotnet test .\backend\LexiLoop.slnx
```

If tests do not exist yet, at minimum verify build and explain that tests are not available.

Inspect git diff before commit.

---

## Git and Local Files

Never commit:
- `.env`
- secrets
- generated audio files
- generated PDF files
- `bin/`
- `obj/`

The `Documents/` folder may be local-only and gitignored depending on the user's workflow.

---

## AI Implementation Boundary

For AI features later:
- Do not call GPT/OpenAI directly from controllers.
- Define application abstractions first.
- Put provider-specific implementation in Infrastructure.
- Keep prompts versioned or traceable when generation quality matters.
