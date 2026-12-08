import { expect, it, vi } from "vitest";
import { result } from "./workspaceFixtures";

vi.mock("../src/features/auth/firebaseClient", () => ({
  apiIdentity: async () => ({ uid: "fixture-user", token: "fixture-token-not-a-credential" }),
  currentIdentityId: () => "fixture-user",
}));
it("sends authenticated resolve and save requests using current API contracts", async () => {
  const send = vi.fn()
    .mockResolvedValueOnce(new Response(JSON.stringify(result), { status: 200 }))
    .mockResolvedValueOnce(new Response(JSON.stringify({ id: "saved" }), { status: 200 }));
  vi.stubGlobal("fetch", send);
  vi.resetModules();
  const { api } = await import("../src/api/client");
  const body = { text: "geht", queryLanguage: "de", learningLanguage: "de", referenceLanguage: "en" };
  const response = await api.resolveDictionary(body);
  expect(response.matches[0].lexeme.senses[0].translations[0].translationText).toBe("to go");
  expect(send.mock.calls[0][0]).toBe("/api/dictionary/resolve");
  expect(send.mock.calls[0][1].method).toBe("POST");
  expect(JSON.parse(send.mock.calls[0][1].body)).toEqual(body);
  expect(send.mock.calls[0][1].headers.get("Authorization")).toBe("Bearer fixture-token-not-a-credential");
  await api.saveMeaning({ languagePairId: "pair-a", senseTranslationId: "translation-a" });
  expect(send.mock.calls[1][0]).toBe("/api/user/vocabulary");
  expect(JSON.parse(send.mock.calls[1][1].body)).toEqual({ languagePairId: "pair-a", senseTranslationId: "translation-a" });
  vi.unstubAllGlobals();
});

it("persists the selected pair through an authenticated PUT without a client user ID", async () => {
  const preferred = { id: "pair-a", isPreferred: true };
  const send = vi.fn().mockResolvedValue(new Response(JSON.stringify(preferred), { status: 200 }));
  vi.stubGlobal("fetch", send); vi.resetModules();
  try {
    const { api } = await import("../src/api/client");
    expect(await api.setPreferredLanguagePair("pair-a")).toEqual(preferred);
    expect(send.mock.calls[0][0]).toBe("/api/user/language-pairs/pair-a/preferred");
    expect(send.mock.calls[0][1].method).toBe("PUT");
    expect(send.mock.calls[0][1].body).toBeUndefined();
    expect(send.mock.calls[0][1].headers.get("Authorization")).toBe("Bearer fixture-token-not-a-credential");
  } finally { vi.unstubAllGlobals(); }
});
