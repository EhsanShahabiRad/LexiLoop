# LexiLoop Frontend MVP

Small React + Vite + TypeScript frontend for testing the current LexiLoop backend flows.

## Setup

```powershell
cd frontend
npm install
Copy-Item .env.example .env
npm run dev
```

Default backend URL:

```txt
VITE_API_BASE_URL=https://localhost:7049
```

The Vite dev server proxies `/api` requests to `VITE_API_BASE_URL`, which avoids browser CORS friction during local testing.

## Scripts

```powershell
npm run dev
npm run build
npm run preview
```

## Scope

Implemented for manual testing:
- languages
- user language pairs
- dictionary lookup
- saved vocabulary
- collections
- collection items

Not implemented:
- authentication
- flashcards
- PDF export
- audio
- AI
