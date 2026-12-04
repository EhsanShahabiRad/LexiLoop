import test from "node:test";
import assert from "node:assert/strict";
import { createAuthenticatedTransport, ApiError } from "../src/api/transport.ts";

test("attaches the current ID token and replaces caller-supplied Authorization", async () => {
  let sent;
  const request = createAuthenticatedTransport(async () => ({ uid: "alice", token: "fixture-token" }),
    () => "alice", async (_, init) => { sent = init; return Response.json({ ok: true }); });
  assert.deepEqual(await request("/api/auth/session", { headers: { Authorization: "wrong", "X-Test": "kept" } }), { ok: true });
  assert.equal(sent.headers.get("Authorization"), "Bearer fixture-token");
  assert.equal(sent.headers.get("X-Test"), "kept");
});

test("signed-out requests never contact the API", async () => {
  let called = false;
  const request = createAuthenticatedTransport(async () => { throw Error("not called"); },
    () => null, async () => { called = true; return Response.json({}); });
  await assert.rejects(request("/api/user/vocabulary"), /auth.signInRequired/);
  assert.equal(called, false);
});

test("changing user while obtaining a token prevents the request", async () => {
  let uid = "alice", called = false;
  const request = createAuthenticatedTransport(async () => { uid = "bob"; return { uid: "alice", token: "fixture" }; },
    () => uid, async () => { called = true; return Response.json({}); });
  await assert.rejects(request("/api/user/vocabulary"), /auth.sessionChanged/);
  assert.equal(called, false);
});

for (const next of ["bob", null]) test(`discard another user's response after switching to ${next}`, async () => {
  let uid = "alice";
  const request = createAuthenticatedTransport(async () => ({ uid, token: "fixture" }),
    () => uid, async () => { uid = next; return Response.json({ vocabulary: "alice-only" }); });
  await assert.rejects(request("/api/user/vocabulary"), /auth.sessionChanged/);
});

test("a switch during response decoding cannot expose the old payload", async () => {
  let uid = "alice";
  const request = createAuthenticatedTransport(async () => ({ uid, token: "fixture" }), () => uid,
    async () => ({ ok: true, status: 200, json: async () => { uid = "bob"; return { private: "alice-only" }; } }));
  await assert.rejects(request("/api/user/vocabulary"), /auth.sessionChanged/);
});

test("401 is preserved and does not fall back to a fake or anonymous user", async () => {
  let calls = 0;
  const request = createAuthenticatedTransport(async () => ({ uid: "alice", token: "fixture" }), () => "alice",
    async () => { calls++; return new Response("", { status: 401 }); });
  await assert.rejects(request("/api/user/vocabulary"), e => e instanceof ApiError && e.status === 401);
  assert.equal(calls, 1);
});

test("204 responses need no JSON body", async () => {
  const request = createAuthenticatedTransport(async () => ({ uid: "alice", token: "fixture" }), () => "alice",
    async () => new Response(null, { status: 204 }));
  assert.equal(await request("/api/user/vocabulary/meaning", { method: "DELETE" }), undefined);
});
