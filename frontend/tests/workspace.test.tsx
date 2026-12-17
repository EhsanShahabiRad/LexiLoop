import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { StrictMode } from "react";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";
import { fixtureClient, languages, meaning, pair, result, user } from "./workspaceFixtures";
import type { ApiClient } from "../src/api/client";
import { recentStorageKey } from "../src/features/dictionary/recentSearches";
import { useDictionaryLookup } from "../src/features/dictionary/hooks/useDictionaryLookup";
import { renderHook } from "@testing-library/react";
import { useVocabulary } from "../src/features/vocabulary/hooks/useVocabulary";

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (reason: Error) => void;
  const promise = new Promise<T>((yes, no) => { resolve = yes; reject = no; });
  return { promise, resolve, reject };
}
async function mount(client = fixtureClient(), onSignOut = vi.fn()) {
  render(<StrictMode><ThemeProvider><App user={user} onSignOut={onSignOut} client={client} /></ThemeProvider></StrictMode>);
  await screen.findByText("Loaded vocabulary");
  return { client, onSignOut };
}
async function search(text = "geht") {
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: text } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  await screen.findByText("to go", { selector: "strong > bdi" });
}
const feature = (name: string) => within(screen.getByRole("navigation", { name: "LexiLoop features" }))
  .getByRole("button", { name });
async function switchToFrench() {
  fireEvent.click(screen.getByRole("button", { name: /German.*English/ }));
  fireEvent.change(screen.getByLabelText("Reference language"), { target: { value: languages[2].id } });
  fireEvent.click(screen.getByRole("button", { name: "Apply" }));
  await screen.findByRole("button", { name: /German.*French/ });
}
beforeEach(async () => { await i18n.changeLanguage("en"); });

describe("learning workspace", () => {
  it("uses explicit resolution, preserves input case and renders lexeme/sense/form details", async () => {
    const client = fixtureClient();
    const resolve = vi.spyOn(client, "resolveDictionary");
    await mount(client);
    await search("  Geht  ");
    expect(resolve).toHaveBeenLastCalledWith({ text: "Geht", queryLanguage: "de", learningLanguage: "de", referenceLanguage: "en" });
    expect(screen.getByRole("heading", { level: 4, name: "Verb" })).toBeTruthy();
    expect(screen.getByText("geht is a form of gehen.")).toBeTruthy();
    fireEvent.click(screen.getByText("Word details"));
    const forms = within(screen.getByRole("table", { name: "Verb forms" }));
    expect(forms.getByRole("columnheader", { name: "Person" })).toBeTruthy();
    expect(forms.getByRole("cell", { name: "third" })).toBeTruthy();
    const grammar = within(screen.getByRole("table", { name: "Grammar" }));
    expect(grammar.getByRole("row", { name: "Reflexive No" })).toBeTruthy();
    expect(grammar.getByRole("row", { name: "Irregular Yes" })).toBeTruthy();
    expect(screen.getByRole("table", { name: "Pronunciation" })).toBeTruthy();
    expect(within(screen.getByRole("table", { name: "Related words" })).getByRole("cell", { name: "laufen" })).toBeTruthy();
    expect(within(screen.getByRole("table", { name: "Examples" })).getByRole("cell", { name: "We are going home." })).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Search language"), { target: { value: "en" } });
    await search("go");
    expect(resolve).toHaveBeenLastCalledWith({ text: "go", queryLanguage: "en", learningLanguage: "de", referenceLanguage: "en" });
  });

  it("preserves deduplicated saving and existing saved membership outside the compact cards", async () => {
    const client = fixtureClient();
    const save = vi.spyOn(client, "saveMeaning");
    const hook = renderHook(() => useVocabulary(pair.id, client));
    await waitFor(() => expect(hook.result.current.status).toBe("ready"));
    await act(async () => {
      await Promise.all([hook.result.current.saveMeaning(result.matches[0].lexeme.senses[0].translations[0]),
        hook.result.current.saveMeaning(result.matches[0].lexeme.senses[0].translations[0])]);
    });
    expect(save).toHaveBeenCalledTimes(1); hook.unmount();
    await mount(client);
    fireEvent.click(feature("Leitner"));
    expect(await screen.findByText("to go", { selector: "span > bdi" })).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Remove" }));
    fireEvent.click(screen.getByRole("button", { name: "Cancel" }));
    expect(await client.getVocabulary(pair.id)).toHaveLength(1);
    fireEvent.click(screen.getByRole("button", { name: "Remove" }));
    fireEvent.click(screen.getByRole("button", { name: "Confirm removal" }));
    await screen.findByText("No items here yet.");
    fireEvent.click(feature("Dictionary"));
    expect(screen.queryByRole("button", { name: "Save" })).toBeNull();
    fireEvent.click(feature("Collections"));
    expect(await screen.findByText("No items here yet.")).toBeTruthy();
  });

  it("creates, renames, adds/removes items and deletes a collection without deleting saved vocabulary", async () => {
    const client = fixtureClient();
    await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: meaning.senseTranslationId });
    await mount(client);
    fireEvent.click(feature("Collections"));
    expect(screen.queryByRole("button", { name: "Delete Selected Collection" })).toBeNull();
    expect(screen.getByRole("button", { name: "Create Collection" }).hasAttribute("disabled")).toBe(true);
    fireEvent.change(screen.getByLabelText("Name"), { target: { value: "Travel" } });
    fireEvent.change(screen.getByLabelText("Tags"), { target: { value: "A1, A1, test" } });
    fireEvent.click(screen.getByRole("button", { name: "Create Collection" }));
    await screen.findByRole("button", { name: "Travel" });
    const travel = (await client.getCollections(pair.id)).find(c => c.name === "Travel")!;
    await client.addCollectionItem(travel.id, (await client.getVocabulary(pair.id))[0].id);
    fireEvent.click(feature("Dictionary")); await search();
    fireEvent.click(feature("Collections"));
    fireEvent.click(screen.getByRole("button", { name: "Leitner system", pressed: false }));
    fireEvent.click(screen.getByRole("button", { name: "Travel" }));
    await screen.findByRole("button", { name: "Remove from Collection" });
    expect((await client.getCollections(pair.id)).find(item => item.name === "Travel")?.tags).toEqual(["A1", "test"]);
    fireEvent.click(screen.getByRole("button", { name: "Remove from Collection" }));
    await screen.findByText("No items here yet.");
    expect(await client.getVocabulary(pair.id)).toHaveLength(1);
    fireEvent.change(screen.getByLabelText("Rename"), { target: { value: "Trips" } });
    fireEvent.click(screen.getByRole("button", { name: "Rename" }));
    await screen.findByRole("button", { name: "Trips" });
    fireEvent.click(screen.getByRole("button", { name: "Delete Selected Collection" }));
    fireEvent.click(screen.getByRole("button", { name: "Confirm deletion" }));
    await waitFor(() => expect(screen.queryByRole("button", { name: "Trips" })).toBeNull());
    expect(await client.getVocabulary(pair.id)).toHaveLength(1);
  });

  it("filters Saved by collection membership before applying the text filter", async () => {
    const client = fixtureClient();
    await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: meaning.senseTranslationId });
    const collection = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
    await mount(client);
    fireEvent.click(feature("Leitner"));
    await screen.findByText("to go", { selector: "span > bdi" });
    fireEvent.change(screen.getByLabelText("Collections"), { target: { value: collection.id } });
    await screen.findByText("No items here yet.");
    expect(screen.queryByText("to go", { selector: "span > bdi" })).toBeNull();
    fireEvent.change(screen.getByLabelText("Collections"), { target: { value: "leitner" } });
    await screen.findByText("to go", { selector: "span > bdi" });
    fireEvent.change(screen.getByLabelText("Filter collection words"), { target: { value: "unknown" } });
    expect(screen.getByText("No matching saved meanings.")).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Filter collection words"), { target: { value: "GO" } });
    expect(screen.getByText("to go", { selector: "span > bdi" })).toBeTruthy();
  });

  it("deduplicates and removes recent searches, scoped to user and pair", async () => {
    localStorage.setItem(recentStorageKey("another-user"), JSON.stringify([{ text: "secret" }]));
    await mount();
    await search(); await search();
    fireEvent.click(screen.getByRole("button", { name: "Back to search" }));
    await screen.findByRole("region", { name: "Recent searches" });
    const recent = screen.getByRole("region", { name: "Recent searches" });
    expect(within(recent).getAllByRole("button", { name: /geht de/ })).toHaveLength(1);
    fireEvent.click(within(recent).getByRole("button", { name: "Remove geht from recent searches" }));
    expect(screen.getByText("Your recent searches for this language pair will appear here.")).toBeTruthy();
    await search();
    await switchToFrench();
    expect(screen.queryByRole("button", { name: /geht de/ })).toBeNull();
    expect(localStorage.getItem(recentStorageKey("another-user"))).toContain("secret");
  });

  it("shows a real profile, applies preferences and invokes sign out", async () => {
    const { onSignOut } = await mount();
    fireEvent.click(feature("Profile"));
    expect(screen.getByRole("heading", { name: user.displayName! })).toBeTruthy();
    expect(screen.getByText(user.email)).toBeTruthy();
    expect(screen.getByText("Email verified")).toBeTruthy();
    const profile = screen.getByRole("heading", { name: "Preferences" }).closest("article")!;
    fireEvent.change(within(profile).getByLabelText("Mode"), { target: { value: "dark" } });
    expect(document.documentElement.dataset.mode).toBe("dark");
    fireEvent.click(within(screen.getByRole("heading", { name: user.displayName! }).closest("article")!)
      .getByRole("button", { name: "Sign out" }));
    expect(onSignOut).toHaveBeenCalledTimes(1);
  });

  it("clears stale results on errors and allows retry", async () => {
    const { client } = await mount();
    await search();
    vi.spyOn(client, "resolveDictionary").mockRejectedValueOnce(new Error("Search is temporarily unavailable."));
    fireEvent.click(screen.getByRole("button", { name: "Search" }));
    expect(await screen.findByRole("alert")).toBeTruthy();
    expect(screen.queryByText("to go", { selector: "strong > bdi" })).toBeNull();
    await search();
  });

  it("shows not found distinctly from a failed request", async () => {
    const client = fixtureClient();
    client.resolveDictionary = async body => ({ ...result, queryText: body.text, status: "not_found", matches: [] });
    await mount(client);
    fireEvent.change(screen.getByLabelText("Text"), { target: { value: "unknown" } });
    fireEvent.click(screen.getByRole("button", { name: "Search" }));
    await screen.findByText("No matching meanings found.");
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("can recover from initial saved/collection failures", async () => {
    const client = fixtureClient();
    const saved = vi.spyOn(client, "getVocabulary").mockRejectedValue(new Error("Saved unavailable"));
    const lists = vi.spyOn(client, "getCollections").mockRejectedValue(new Error("Lists unavailable"));
    render(<ThemeProvider><App user={user} onSignOut={() => {}} client={client} /></ThemeProvider>);
    await screen.findByText("Saved unavailable");
    saved.mockRestore();
    fireEvent.click(screen.getByRole("button", { name: "Retry word data" }));
    await screen.findByText("Loaded vocabulary");
    fireEvent.click(feature("Collections"));
    await screen.findByText("Lists unavailable");
    lists.mockRestore();
    fireEvent.click(screen.getByRole("button", { name: "Retry collections" }));
    await screen.findByRole("button", { name: "Leitner system", pressed: true });
  });

  it("does not display the old pair's delayed saved data after switching", async () => {
    const client = fixtureClient();
    const pending = deferred<typeof meaning[]>();
    client.getVocabulary = id => id === pair.id ? pending.promise : Promise.resolve([]);
    render(<ThemeProvider><App user={user} onSignOut={() => {}} client={client} /></ThemeProvider>);
    await screen.findByRole("button", { name: /German.*English/ });
    await switchToFrench();
    fireEvent.click(feature("Leitner"));
    await act(async () => { pending.resolve([meaning]); });
    expect(screen.queryByText("to go", { selector: "span > bdi" })).toBeNull();
    expect(await screen.findByText(i18n.t("collections.states.noSelection"))).toBeTruthy();
  });

  it("ignores delayed collection item responses after another collection is selected", async () => {
    const client = fixtureClient();
    const saved = await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: meaning.senseTranslationId });
    await client.createCollection({ languagePairId: pair.id, name: "Travel" });
    const old = deferred<Awaited<ReturnType<ApiClient["getCollectionItems"]>>>();
    const normal = client.getCollectionItems;
    client.getCollectionItems = id => id === "leitner" ? old.promise : normal(id);
    await mount(client);
    fireEvent.click(feature("Collections"));
    fireEvent.click(screen.getByRole("button", { name: "Travel" }));
    await screen.findByText("No items here yet.");
    await act(async () => { old.resolve([{ ...saved, collectionId: "leitner", userMeaningId: saved.id }]); });
    expect(screen.queryByRole("button", { name: "Remove from Collection" })).toBeNull();
  });
});

describe("search concurrency", () => {
  it("keeps the most recent response when an older search finishes later", async () => {
    const client = fixtureClient();
    const older = deferred<typeof result>();
    const newer = deferred<typeof result>();
    client.resolveDictionary = body => body.text === "old" ? older.promise : newer.promise;
    const { result: hook } = renderHook(() => useDictionaryLookup(pair, user.id, client));
    act(() => { void hook.current.lookupRecentSearch({ text: "old", queryLanguage: "de", sourceLanguageCode: "de", targetLanguageCode: "en", searchedAtUtc: "2026-12-01T10:00:00Z" }); });
    act(() => { void hook.current.lookupRecentSearch({ text: "new", queryLanguage: "de", sourceLanguageCode: "de", targetLanguageCode: "en", searchedAtUtc: "2026-12-01T10:00:00Z" }); });
    await act(async () => { newer.resolve({ ...result, queryText: "new" }); });
    await act(async () => { older.resolve({ ...result, queryText: "old" }); });
    expect(hook.current.lookupResult?.queryText).toBe("new");
    expect(hook.current.recentSearches.map(item => item.text)).toEqual(["new"]);
  });

  it("never persists an in-flight search after unmount/account change", async () => {
    const client = fixtureClient();
    const pending = deferred<typeof result>();
    client.resolveDictionary = () => pending.promise;
    const { result: hook, unmount } = renderHook(() => useDictionaryLookup(pair, user.id, client));
    act(() => { void hook.current.lookupRecentSearch({ text: "old", queryLanguage: "de", sourceLanguageCode: "de", targetLanguageCode: "en", searchedAtUtc: "2026-12-01T10:00:00Z" }); });
    unmount();
    await act(async () => { pending.resolve(result); });
    expect(localStorage.getItem(recentStorageKey(user.id))).toBeNull();
  });
});
