# LexiLoop

LexiLoop combines a shared PostgreSQL dictionary with personal collections and
five-box Leitner review. The current AI dictionary scope is German verbs with
English as the reference language. Search accepts a headword, a German form or
an English reverse query. Other parts of speech are not part of this milestone.

## Layout

- backend: .NET 10 API, Application, Domain, Infrastructure and automated tests.
- frontend: React, TypeScript and Vite.
- research: removable thesis baselines, measurements, experiments and exports.
- Documents: six canonical project documents and local task reports. This folder
  is intentionally ignored by Git; it is included explicitly in the source freeze.

The backend does not depend on research. Dictionary data is shared; vocabulary,
language preferences, collection memberships and Leitner state belong to users.

## Prerequisites and configuration

Use a .NET 10 SDK, PostgreSQL and a Node.js release supported by the locked Vite
version (Node 22.12+ or a compatible Node 24 release), with npm. The stabilization
checks used SDK 10.0.201, Node 24.24.0 and PostgreSQL 16.

Create backend/.env and frontend/.env from their corresponding .env.example
files if local files do not already exist. Never overwrite an existing .env.

Backend configuration:

- DATABASE_CONNECTION_STRING selects the actual application database.
- FIREBASE_PROJECT_ID must identify the Firebase project used by the frontend.
- OPENAI_API_KEY is backend-only.
- OPENAI_DICTIONARY_MAPPING_MODEL and OPENAI_DICTIONARY_CONTENT_MODEL select the
  mapping and content/verification models. Other profile overrides are listed
  in backend/.env.example. Custom models require explicit reasoning/prices and
  compatible Responses input counting and strict JSON Schema.
- Google Translate is a separate integration; its optional settings are also
  documented in the backend example.

Frontend configuration:

- VITE_API_BASE_URL selects the backend origin (normally http://localhost:5120).
- VITE_FIREBASE_API_KEY, VITE_FIREBASE_AUTH_DOMAIN, VITE_FIREBASE_PROJECT_ID and
  VITE_FIREBASE_APP_ID configure the Firebase web client.
- Enable Google sign-in in Firebase Authentication and authorize the frontend
  development hostname. Firebase web configuration is not a backend credential.

Keep actual keys, passwords, tokens and environment files out of source control
and research artifacts. Restart the backend after backend configuration changes.

## Install, build and run

From the repository root:

~~~powershell
dotnet restore .\backend\LexiLoop.slnx
dotnet build .\backend\LexiLoop.slnx
~~~

Install the frontend from its lockfile:

~~~powershell
Push-Location .\frontend
npm ci
npm run build
Pop-Location
~~~

Schema changes are applied explicitly, not by resetting the database. For an
initial setup, first verify that the configured connection selects the intended
database, then use an available dotnet-ef 10 tool:

~~~powershell
dotnet ef database update --project .\backend\src\LexiLoop.Infrastructure --startup-project .\backend\src\LexiLoop.Api
~~~

Do not regenerate the existing migrations merely to start the application.

Start the backend:

~~~powershell
dotnet run --project .\backend\src\LexiLoop.Api --launch-profile https
~~~

The standard profile exposes http://localhost:5120 and https://localhost:7049.
Development Swagger is available at http://localhost:5120/swagger/index.html.
HTTPS may require trusting the local development certificate.

In another terminal:

~~~powershell
Push-Location .\frontend
npm run dev
Pop-Location
~~~

Open the frontend URL printed by Vite (normally http://localhost:5173) and sign
in with Google. The frontend obtains Firebase ID tokens; the backend validates
them and resolves a server-owned local user. A new user receives the User role.

Development AI activation persists across restarts and intentionally has no
local monetary ceiling. The provider dashboard remains the operator's spending
control. Research runs use a separate finite one-shot allocation.

## Dictionary and learning behavior

1. Select the learning and reference languages; the preferred pair is persisted.
2. Search the database first. Missing supported verb identity/core can invoke AI.
3. New core data is validated, independently verified, persisted atomically and
   reread from PostgreSQL. Cached usable data returns without unconditional AI.
4. Select a translation to view its details. Grammar, forms, relations and missing
   per-translation definitions are loaded through their scoped on-demand paths.
5. The green action toggles Leitner membership. The collection action opens
   membership checkboxes and collection creation. There is no aggregate Saved
   Vocabulary collection.
6. Review only Leitner members. Reveal the answer, then choose remembered/again.
   Correct answers advance up to box 5; incorrect answers return to box 1.
   Destination intervals are 1, 3, 7, 14 and 30 days. New items are immediately due.

Removing one membership preserves other collections and learning history.
Contextual AI learning sentences and cloze exercises are outside this freeze.

## Automated verification

~~~powershell
dotnet test .\backend\LexiLoop.slnx
dotnet build .\research\LexiLoop.Research.slnx
dotnet test .\research\LexiLoop.Research.slnx
node --test .\research\experiments\german-verbs-pilot-v1\analyze.test.mjs
node --test .\research\tools\freeze-implementation.test.mjs
Push-Location .\frontend
npm test
npm run build
Pop-Location
~~~

Automated provider tests use synthetic transports, not paid OpenAI calls.
Historical PostgreSQL cases remain explicit opt-ins. Never redirect tests that
create/reset snapshots to the normal application database.

The current authenticated dictionary-to-learning HTTP check, collection save
check and Leitner migration/concurrency check use a previously approved
disposable loopback server on port 55480. Before running them, independently
verify its server user and exact data directory, then set the matching guards:

~~~powershell
$env:LEXILOOP_STABILIZATION_POSTGRES='1'
$env:LEXILOOP_STABILIZATION_PGDATA='<approved-test-cluster-directory>'
$env:LEXILOOP_COLLECTION_SAVE_POSTGRES='1'
$env:LEXILOOP_COLLECTION_SAVE_PGDATA=$env:LEXILOOP_STABILIZATION_PGDATA
dotnet test .\backend\LexiLoop.slnx
~~~

The HTTP test pins generated RSA signing keys to the real Firebase validation
middleware and exercises real PostgreSQL services. It does not contact Google.
Frontend tests cover reveal/navigation/session behavior separately.

If a running API locks build output, use a task-specific temporary OutDir rather
than stopping someone else's process. Schema tests that locate Documents above
the test output require a current DBML copy in that temporary parent directory.

If npm reports a locally untrusted certificate chain, use the operating system
trust store where supported (Node --use-system-ca); do not disable TLS checks.
A clean temporary source copy can isolate verification from a damaged local
node_modules tree without changing package manifests or the lockfile.

## Thesis implementation freeze and the second run

The local source snapshot is
research/freezes/thesis-stabilization-2026-12-13-v1.source.json. It preserves exact
file bytes as base64, including current uncommitted/untracked source and the
canonical documents. Credentials, build output, dependencies, databases, old
measurement artifacts and task reports are excluded. It creates no Git commit,
tag, ZIP or file hash.

Verify the current implementation against that snapshot:

~~~powershell
node .\research\tools\freeze-implementation.mjs verify .\research\freezes\thesis-stabilization-2026-12-13-v1.source.json
~~~

Creating a different snapshot requires a new output filename; existing snapshots
cannot be overwritten. Verification compares bytes and the complete selected
source inventory, so source additions/deletions also invalidate a freeze.

Keep the first pilot and its failures unchanged. The second comparison should
use the same frozen plan, model profiles, reference/rubric, initial snapshots,
three baselines, scenarios and repetitions. Record the packing/billing fixes as
the intervention. It is before/after regression evidence on observed cases;
generalization requires a separate independently prepared held-out set.

No second paid run is enabled by this freeze. Prepare a new concrete run plan,
finite allocation, expiry and verified disposable target before executing it.
See research/README.md, research/COMPARATIVE_BENCHMARK.md and the experiment's
PROTOCOL.md/RESULTS.md for operations, measurements and scientific limits.

## Known limitations

This milestone is not human-adjudicated linguistic gold or production-security
certification. The first pilot's Hybrid context failures remain historical
evidence; live improvement must be measured by the second run.

The dependency audit reports existing backend and frontend advisories. Audit
completion does not mean every dependency is vulnerability-free. Dependency
upgrades need their own compatibility checks and are not silently mixed into
this verifier/billing comparison. See the stabilization report under
Documents/Reports for actual verification, findings and remaining limitations.
