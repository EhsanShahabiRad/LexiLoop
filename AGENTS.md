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

After every meaningful implementation task, create a detailed report file under:

```txt
Documents/Reports/
```

Recommended naming:

```txt
YYYY-MM-DD_TASK_NAME_Report.md
```

The report is mandatory for all non-trivial tasks.

The report must be detailed enough that the user can send it to ChatGPT for architecture/code review without re-sending the whole project.

### Required Report Structure

#### 1. Task Summary

- what was requested
- what was completed
- what was intentionally not changed
- risk level:
  - low
  - medium
  - high
- affected layers:
  - Domain
  - Infrastructure
  - API
  - Frontend
  - Database
  - Documentation
  - Workflow
  - DevOps

#### 2. Files Changed

For every changed file include:

- file path
- change type:
  - created
  - modified
  - renamed
  - deleted
- reason for the change
- detailed explanation of the change

For modified files:
- include important before/after code snippets
- explain exactly what changed
- explain why the change was made

For newly created files:
- small files: include the full file content in the report
- large files: include important sections/snippets and summarize the rest

For deleted files:
- explain why the file was removed

#### 3. Architecture Notes

- architectural decisions
- preserved boundaries
- invariants or domain rules affected
- risks/tradeoffs/assumptions

#### 4. Important Invariants Preserved

- domain and business rules that remain unchanged
- cross-layer boundaries that remain intact
- state ownership rules that remain intact

Examples:
- `UserMeaning` still owns learning state
- shared dictionary data remains reusable
- `Meaning.SourceLanguageId` invariant preserved
- language pair isolation preserved

#### 5. Architectural Impact

- reduced coupling
- improved component boundaries
- improved scalability
- reduced technical debt
- improved state ownership
- any negative or neutral impact worth noting

#### 6. Verification

- commands run
- build results
- test results
- frontend verification if relevant
- manual verification notes

#### 7. Follow-up Recommendations

- anything that should be reviewed
- technical debt
- recommended next steps

### Important Rules

- Never include secrets or `.env` values.
- Never include generated `node_modules`, `bin`, `obj`, `dist`, or build artifacts.
- Avoid dumping huge generated files unless directly relevant.
- Keep reports readable and review-oriented.
- Reports should focus on important implementation details and architecture reasoning, not only raw diffs.

---

## Domain Rules

Important product/domain rules:

- Dictionary data is shared.
- User learning data is personal.
- `UserMeaning` stores the user's saved meaning and learning state.
- Collections are generic reusable lists.
- Collections should support flashcards, PDF export, audio, and AI exercises.
- Learning state must not be stored in `CollectionItem`.
- When a `UserLanguagePair` is created, create a default system collection named `Leitner`.
- A `Meaning` must match the source and target languages of the related `UserLanguagePair`.
- A `CollectionItem` must belong to the same language pair as its `UserMeaning`.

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

Current implementation order:

1. Project cleanup and documentation
2. Domain foundation
3. EF Core / PostgreSQL foundation
4. Languages and language pairs
5. Dictionary model
6. User saved meanings
7. Collections
8. Flashcards / Leitner
9. PDF export
10. Audio generation and internal player
11. AI exercise generation

Do not start audio or AI features before the core vocabulary, collections, and learning flow are stable.

---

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
