# Thesis implementation source freeze

The adjacent thesis-stabilization-2026-12-13-v1.source.json contains exact selected
file bytes as base64, including uncommitted/untracked code and canonical documents.

Verify from the repository root:

~~~powershell
node .\research\tools\freeze-implementation.mjs verify .\research\freezes\thesis-stabilization-2026-12-13-v1.source.json
~~~

Creation refuses overwrite. Verification compares bytes and inventory without
file hashes. Credentials,environment files,build output,dependencies,databases,
observations,task reports and this folder itself are excluded.

This is a local implementation milestone,not linguistic gold,paid-run approval or
production-security certification. Existing dependency advisories are documented.
Keep the first pilot unchanged and use the same frozen plan/profiles/rubric for
the second comparison under a new finite allocation/expiry. No commit/tag/push/ZIP.
