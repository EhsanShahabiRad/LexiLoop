# LexiLoop Frontend MVP

Small React + Vite + TypeScript frontend for testing the current LexiLoop backend flows.

## Setup

```powershell
cd frontend
npm install
if (-not (Test-Path .env)) { Copy-Item .env.example .env }
npm run dev
```

The committed `.env.example` and Vite development-proxy fallback use:

```txt
VITE_API_BASE_URL=http://localhost:5120
```

Start the backend separately from the repository root:

```powershell
dotnet run --project .\backend\src\LexiLoop.Api\LexiLoop.Api.csproj --launch-profile https
```

That profile exposes HTTP on port 5120 and HTTPS on port 7049. The Vite development server normally uses port 5173 and proxies `/api` and `/openapi` to `VITE_API_BASE_URL`; its proxy accepts the local development HTTPS certificate when HTTPS is selected. Development requests are relative and avoid a separate browser CORS path.

The production/preview API client uses `VITE_API_BASE_URL` directly and falls back to `https://localhost:7049` if unset. Vite's development proxy is not a production deployment/CORS configuration. Keep local `.env` values private; the setup command does not overwrite an existing file.

## Scripts

```powershell
npm run dev
npm run build
npm run preview
```

## Current Dictionary Compatibility

The backend now returns `queryText`, language/cached/found metadata, and `matches[]`. Each match contains `matchType`, `matchedText`, `matchedFormIds`, `word`, and `lexeme`. POS, entry kind, forms, grammar profiles, pronunciations, and lexeme examples belong to the lexeme; senses own translations and sense examples.

The current `src/api/types.ts` and Dictionary view still expect the older top-level `word`/`senses` response and older child DTOs. They have not been migrated. A backend Swagger success therefore does not prove that this UI renders results correctly. Aligning those types/view mappings and verifying rendering/saving is the next recommended separate implementation task; this README update does not fix source code.

The API client calls read-only `GET /api/dictionary/lookup` with `sourceLanguage`, `targetLanguage`, `text`, and optional `languagePairId`. It does not use `POST /api/dictionary/resolve`; that endpoint is still planned. The component/work-item schema foundation is implemented in the backend, but runtime AI orchestration/provider calls are not.

For a backend-only smoke check, open `http://localhost:5120/swagger` and execute GET lookup, for example with `de`, `en`, and `gehen`. The dated 2026-11-22 cleanup checkpoint preserved words/translations and left example arrays empty; see the canonical Active Development Log for evidence. That cleanup does not remove the example model or enable generation.

Project status/decisions belong in `../Documents/04_LexiLoop_Active_Development_Log.md` and the other canonical documents. Source inspection does not replace a current frontend build or UI test.

## Scope

Implemented for manual testing:
- languages
- user language pairs
- dictionary search UI shell (current backend response compatibility is pending)
- saved vocabulary
- collections
- collection items

Not implemented:
- authentication
- flashcards
- PDF export
- audio
- live AI dictionary resolution/enrichment and AI exercises
