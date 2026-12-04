import { describe, expect, it } from "vitest";
import { normalizeSearchText, readRecentSearches, recentStorageKey } from "../src/features/dictionary/recentSearches";
describe("recent history storage", () => {
  it("preserves case, sharp s and normalizes composed Unicode", () => {
    expect(normalizeSearchText("  Straße  ")).toBe("Straße");
    expect(normalizeSearchText("gru\u0308ßen")).toBe("grüßen");
  });
  it("handles malformed, blocked and invalid histories without crashing", () => {
    const storage = { getItem: () => "not json" };
    expect(readRecentSearches(storage, "a")).toEqual([]);
    expect(readRecentSearches({ getItem: () => { throw new Error("blocked"); } }, "a")).toEqual([]);
    expect(readRecentSearches({ getItem: () => JSON.stringify([null, {}, { text: "x", sourceLanguageCode: "de",
      targetLanguageCode: "en", searchedAtUtc: "invalid" }]) }, "a")).toEqual([]);
  });
  it("migrates existing user-scoped history without sharing account keys", () => {
    localStorage.setItem(recentStorageKey("a"), JSON.stringify([{ text: "gehen", sourceLanguageCode: "de",
      targetLanguageCode: "en", searchedAt: "2026-12-01T10:00:00Z" }]));
    expect(readRecentSearches(localStorage, "a")[0].queryLanguage).toBe("de");
    expect(readRecentSearches(localStorage, "b")).toEqual([]);
  });
});
