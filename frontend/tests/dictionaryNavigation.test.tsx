import { act, fireEvent, render, renderHook, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";
import { useDictionaryLookup } from "../src/features/dictionary/hooks/useDictionaryLookup";
import type { DictionaryDetailsResult, DictionaryResolutionResultDto } from "../src/api/types";
import { pair, user } from "./workspaceFixtures";
import { translationCardsClient, translationCardsResult } from "./translationCardsFixture";

beforeEach(async () => {
  await i18n.changeLanguage("en");
  window.history.replaceState({ unrelated: "retained" }, "");
  Object.defineProperty(HTMLElement.prototype, "scrollIntoView", { configurable: true, value: vi.fn() });
});
async function mount(client = translationCardsClient()) {
  render(<ThemeProvider><App user={user} client={client} onSignOut={() => {}} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");
}
function search(text = "gehen") {
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: text } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
}
async function home() {
  fireEvent.click(screen.getByRole("button", { name: "Back to search" }));
  await screen.findByRole("region", { name: "Recent searches" });
}
function card(index: number) {
  fireEvent.click(within(screen.getAllByRole("region", { name: "Verb" })[index]).getByRole("button", { name: /^Open details for / }));
}

it("puts search before the hero, hides recents during results and restores them on Back", async () => {
  const client = translationCardsClient(); const resolve = vi.spyOn(client, "resolveDictionary");
  await mount(client); expect(screen.getByRole("region", { name: "Recent searches" })).toBeTruthy();
  search(); expect(screen.queryByRole("region", { name: "Recent searches" })).toBeNull();
  await screen.findByText("Dictionary lookup completed");
  const dock = document.querySelector(".dictionary-search-dock")!;
  const hero = document.querySelector(".dictionary-word-hero")!;
  expect(dock.compareDocumentPosition(hero) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  card(0); await screen.findByText("Stored details are available.");
  await home(); expect(document.querySelector(".meaning-detail-panel")).toBeNull();
  expect(screen.getByRole("button", { name: "gehen de" })).toBeTruthy();
  expect(resolve).toHaveBeenCalledTimes(1);
});

it.each(["empty", "failure"] as const)("keeps recents hidden for %s until Back", async kind => {
  const client = translationCardsClient();
  client.resolveDictionary = async () => {
    if (kind === "failure") throw new Error("Offline fixture");
    return { ...translationCardsResult(), status: "not_found", matches: [] };
  };
  await mount(client); search();
  await screen.findByText(kind === "failure" ? "Offline fixture" : "No matching meanings found.");
  expect(screen.queryByRole("region", { name: "Recent searches" })).toBeNull();
  await home(); expect(screen.queryByText("Offline fixture")).toBeNull();
});

it("Back invalidates pending work and a late response cannot reopen results or add history", async () => {
  const client = translationCardsClient();
  let release!: (value: DictionaryResolutionResultDto) => void;
  client.resolveDictionary = () => new Promise(resolve => { release = resolve; });
  await mount(client); search();
  expect(screen.queryByRole("region", { name: "Recent searches" })).toBeNull();
  await home();
  await act(async () => { release(translationCardsResult()); });
  expect(screen.getByRole("region", { name: "Recent searches" })).toBeTruthy();
  expect(screen.queryByRole("heading", { name: "gehen" })).toBeNull();
  expect(screen.queryByRole("button", { name: "gehen de" })).toBeNull();
});

it("uses one history entry for searches and restores a cached result on browser Forward without a request", async () => {
  const client = translationCardsClient();
  client.resolveDictionary = async body => ({ ...translationCardsResult(), queryText: body.text });
  const resolve = vi.spyOn(client, "resolveDictionary");
  const hook = renderHook(() => useDictionaryLookup(pair, user.id, client));
  const push = vi.spyOn(window.history, "pushState");
  await act(async () => { await hook.result.current.searchWord("gehen", "de"); });
  await act(async () => { await hook.result.current.searchWord("machen", "de"); });
  expect(push).toHaveBeenCalledTimes(1); push.mockRestore();
  expect(window.history.state.unrelated).toBe("retained");
  act(() => window.history.back());
  await waitFor(() => expect(hook.result.current.hasLookupAttempted).toBe(false));
  expect(hook.result.current.lookupResult).toBeNull();
  act(() => window.history.forward());
  await waitFor(() => expect(hook.result.current.hasLookupAttempted).toBe(true));
  expect(hook.result.current.lookupResult?.queryText).toBe("machen");
  expect(resolve).toHaveBeenCalledTimes(2);
});

it("replaces the panel across lexemes and never displays a late sibling response in the selected panel", async () => {
  const client = translationCardsClient(); const result = translationCardsResult();
  const second = structuredClone(result.matches[0]); second.lexeme.id = "lexeme-b";
  second.lexeme.senses = [{ ...second.lexeme.senses[1], id: "second-owner-sense" }];
  result.matches.push(second);
  client.resolveDictionary = async () => structuredClone(result);
  let release!: (value: DictionaryDetailsResult) => void;
  const normal = client.requestDictionaryDetails;
  client.requestDictionaryDetails = request => request.wordSenseId === "card-sense-0"
    ? new Promise(resolve => { release = resolve; }) : normal(request);
  await mount(client); search(); await screen.findByText("Dictionary lookup completed");
  card(0);
  const old = document.querySelector(".meaning-detail-panel")!;
  fireEvent.click(within(document.querySelectorAll(".dictionary-entry")[1] as HTMLElement)
    .getByRole("button", { name: "Open details for to leave" }));
  expect(old.isConnected).toBe(false);
  expect(document.querySelectorAll(".meaning-detail-panel")).toHaveLength(1);
  const current = document.querySelector(".meaning-detail-panel")!;
  expect(current.id).toBe("panel-lexeme-b-second-owner-sense");
  await act(async () => {
    release({ wordLexemeId: "lexeme-a", wordSenseId: "card-sense-0", component: "sense_details",
      status: "ready", requestId: null, reasonCode: null,
      match: { ...result.matches[0], lexeme: { ...result.matches[0].lexeme, senses: [result.matches[0].lexeme.senses[0]] } } });
  });
  expect(document.querySelectorAll(".meaning-detail-panel")).toHaveLength(1);
  expect(document.querySelector(".meaning-detail-panel")).toBe(current);
  expect(current.querySelector("summary")?.textContent).toContain("to leave");
});
