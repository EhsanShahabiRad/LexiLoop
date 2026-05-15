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
