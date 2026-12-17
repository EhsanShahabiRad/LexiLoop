import { act, fireEvent, render, renderHook, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";
import { useVocabulary } from "../src/features/vocabulary/hooks/useVocabulary";
import { ApiError } from "../src/api/transport";
import { fixtureClient, meaning, pair, result, user } from "./workspaceFixtures";

const clientView = (client = fixtureClient()) => {
  render(<ThemeProvider><App user={user} client={client} onSignOut={() => {}} /></ThemeProvider>);
  return client;
};
const feature = (name: string) => within(screen.getByRole("navigation", { name: "LexiLoop features" }))
  .getByRole("button", { name });
async function lookup() {
  await screen.findByText("Loaded vocabulary");
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: "geht" } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  await screen.findByText("Dictionary lookup completed");
}
beforeEach(async () => { await i18n.changeLanguage("en"); });

it("renders multiple POS and multiple senses without flattening lexical ownership", async () => {
  const client = fixtureClient();
  const response = structuredClone(result);
  response.matches.push({ ...structuredClone(result.matches[0]), lexeme: {
    ...structuredClone(result.matches[0].lexeme), id: "lexeme-b", partOfSpeechCode: "noun", partOfSpeechName: "Noun",
    senses: [{ ...structuredClone(result.matches[0].lexeme.senses[0]), id: "sense-b", definitionText: "a different sense",
      translations: [{ ...structuredClone(result.matches[0].lexeme.senses[0].translations[0]), id: "translation-b", translationText: "a walk" }] }],
  } });
  client.resolveDictionary = async () => response;
  clientView(client); await lookup();
  expect(screen.getByRole("heading", { level: 4, name: "Verb" })).toBeTruthy();
  expect(screen.getByRole("heading", { level: 4, name: "Noun" })).toBeTruthy();
  expect(screen.getByText("a walk")).toBeTruthy();
  expect(screen.queryByRole("button", { name: "Save" })).toBeNull();
});

it("replays recent searches and clears only this pair's history", async () => {
  const client = clientView(); const request = vi.spyOn(client, "resolveDictionary");
  await lookup();
  fireEvent.click(screen.getByRole("button", { name: "Back to search" }));
  await screen.findByRole("region", { name: "Recent searches" });
  fireEvent.click(screen.getByRole("button", { name: "geht de" }));
  await waitFor(() => expect(request).toHaveBeenCalledTimes(2));
  await screen.findByText("Dictionary lookup completed");
  fireEvent.click(screen.getByRole("button", { name: "Back to search" }));
  await screen.findByRole("region", { name: "Recent searches" });
  fireEvent.click(screen.getByRole("button", { name: "Clear recent searches" }));
  expect(screen.getByText("Your recent searches for this language pair will appear here.")).toBeTruthy();
});

it("shows a clear error for unavailable/invalid resolution contracts", async () => {
  const client = clientView();
  vi.spyOn(client, "resolveDictionary").mockRejectedValueOnce(new ApiError(503, "503 Service Unavailable"));
  await screen.findByText("Loaded vocabulary");
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: "geht" } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  expect(await screen.findByText("Search is temporarily unavailable.")).toBeTruthy();
  vi.spyOn(client, "resolveDictionary").mockRejectedValueOnce(new ApiError(400, "400 Bad Request"));
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  expect(await screen.findByText("Check your search text and language.")).toBeTruthy();
});

it("keeps a failed save unsaved and allows a second attempt through the vocabulary feature", async () => {
  const client = fixtureClient(); const normal = client.saveMeaning;
  vi.spyOn(client, "saveMeaning").mockRejectedValueOnce(new Error("Save unavailable")).mockImplementation(normal);
  const hook = renderHook(() => useVocabulary(pair.id, client));
  await waitFor(() => expect(hook.result.current.status).toBe("ready"));
  await act(async () => { await hook.result.current.saveMeaning(result.matches[0].lexeme.senses[0].translations[0]); });
  expect(hook.result.current.status).toBe("error"); expect(hook.result.current.message).toBe("Save unavailable");
  expect(hook.result.current.vocabulary).toHaveLength(0);
  await act(async () => { await hook.result.current.loadVocabulary(); });
  await act(async () => { await hook.result.current.saveMeaning(result.matches[0].lexeme.senses[0].translations[0]); });
  expect(hook.result.current.vocabulary).toHaveLength(1);
});

it("shows collection name conflicts without dropping existing collections", async () => {
  clientView(); await screen.findByText("Loaded vocabulary");
  fireEvent.click(feature("Collections"));
  await screen.findByRole("button", { name: "Leitner system" });
  fireEvent.change(screen.getByLabelText("Name"), { target: { value: "Leitner" } });
  fireEvent.click(screen.getByRole("button", { name: "Create Collection" }));
  expect(await screen.findByText("A collection with this name already exists.")).toBeTruthy();
  expect(screen.getByRole("button", { name: "Leitner system" })).toBeTruthy();
});

it("prompts for a pair on an empty account and creates one", async () => {
  const client = fixtureClient(); client.getLanguagePairs = async () => [];
  const createPair = vi.spyOn(client, "createLanguagePair");
  clientView(client);
  await screen.findByText("Choose a language pair");
  fireEvent.click(screen.getByRole("button", { name: "Select a language pair" }));
  fireEvent.change(screen.getByLabelText("Learning language"), { target: { value: "en" } });
  fireEvent.change(screen.getByLabelText("Reference language"), { target: { value: "de" } });
  fireEvent.click(screen.getByRole("button", { name: "Apply" }));
  await screen.findByRole("button", { name: /Learning: English.*Reference: German/ });
  expect(createPair).toHaveBeenCalledWith({ sourceLanguageId: "en", targetLanguageId: "de" });
  await screen.findByLabelText("Text");
});

it("reports collection-item failures and recovers in Saved", async () => {
  const client = fixtureClient();
  const saved = await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: meaning.senseTranslationId });
  await client.addCollectionItem("leitner", saved.id);
  const normal = client.getCollectionItems;
  vi.spyOn(client, "getCollectionItems").mockRejectedValue(new Error("Items unavailable"));
  clientView(client); await screen.findByText("Loaded vocabulary");
  fireEvent.click(feature("Leitner"));
  fireEvent.change(screen.getByLabelText("Collections"), { target: { value: "leitner" } });
  await screen.findByText("Items unavailable");
  vi.spyOn(client, "getCollectionItems").mockImplementation(normal);
  fireEvent.click(screen.getByRole("button", { name: "Try again" }));
  await screen.findByText("to go", { selector: "span > bdi" });
  expect(screen.queryByText("Items unavailable")).toBeNull();
});
