import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, afterEach, expect, it, vi } from "vitest";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";
import { pair, user } from "./workspaceFixtures";
import { translationCardsClient, translationCardsResult } from "./translationCardsFixture";

beforeEach(async () => {
  await i18n.changeLanguage("en");
  Object.defineProperty(HTMLElement.prototype, "scrollIntoView", { configurable: true, value: vi.fn() });
});
afterEach(() => { vi.unstubAllGlobals(); });
async function mountSearch(client = translationCardsClient()) {
  render(<ThemeProvider><App user={user} client={client} onSignOut={() => {}} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: "gehen" } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  await screen.findByText("Dictionary lookup completed"); return client;
}
function selectCard(text: string) {
  fireEvent.click(screen.getByRole("button", { name: "Open details for " + text }));
  return document.querySelector(".meaning-detail-panel")! as HTMLDetailsElement;
}

it("opens and focuses only the chosen sense, reuses cached details and keeps summaries clean", async () => {
  const client = translationCardsClient(); const details = vi.spyOn(client, "requestDictionaryDetails");
  await mountSearch(client);
  expect(details).not.toHaveBeenCalled(); expect(screen.queryByRole("button", { name: "Save" })).toBeNull();
  const panel = selectCard("to leave");
  await within(panel).findByText("Stored details are available.");
  expect(details).toHaveBeenCalledTimes(1);
  expect(details.mock.calls[0][0]).toEqual({ wordLexemeId: "lexeme-a", wordSenseId: "card-sense-1",
    referenceLanguage: "en", component: "sense_details", selector: null });
  expect(panel.open).toBe(true); expect(panel.querySelector("summary")).toBe(document.activeElement);
  expect(document.getElementById("panel-lexeme-a-card-sense-0")).toBeNull();
  expect(within(screen.getAllByRole("region", { name: "Verb" })[1]).queryByRole("button", { name: "Save" })).toBeNull();
  selectCard("to leave"); await act(async () => { await Promise.resolve(); });
  expect(details).toHaveBeenCalledTimes(1);
  const other = selectCard("to work"); await within(other).findByText("Stored details are available.");
  expect(details).toHaveBeenCalledTimes(2); expect(panel.isConnected).toBe(true);
  expect(document.querySelectorAll(".meaning-detail-panel")).toHaveLength(1);
  expect(document.getElementById("panel-lexeme-a-card-sense-1")).toBeNull();
  selectCard("to leave"); await act(async () => { await Promise.resolve(); });
  expect(details).toHaveBeenCalledTimes(2);
  expect(document.querySelectorAll(".meaning-detail-panel")).toHaveLength(1);
});

it("saves the chosen equivalent and adds only its saved identity to the selected collection", async () => {
  const client = translationCardsClient(); const travel = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  const save = vi.spyOn(client, "saveMeaning"); const add = vi.spyOn(client, "addCollectionItem");
  await mountSearch(client); const panel = selectCard("to leave"); const ui = within(panel);
  await ui.findByText("Stored details are available.");
  fireEvent.change(ui.getByLabelText("Collection for to leave"), { target: { value: travel.id } });
  expect((ui.getByRole("button", { name: "Add to collection" }) as HTMLButtonElement).disabled).toBe(true);
  fireEvent.click(ui.getByRole("button", { name: "Save" }));
  await ui.findByRole("button", { name: "saved" });
  await waitFor(() => expect((ui.getByRole("button", { name: "Add to collection" }) as HTMLButtonElement).disabled).toBe(false));
  fireEvent.click(ui.getByRole("button", { name: "Add to collection" }));
  await ui.findByRole("button", { name: "Added" });
  expect(save).toHaveBeenCalledTimes(1);
  expect(save).toHaveBeenCalledWith({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0" });
  expect(add).toHaveBeenCalledTimes(1); expect(add).toHaveBeenCalledWith(travel.id, "meaning-card-translation-1-0");
});

it("shows a collection failure without losing the saved meaning and permits an explicit retry", async () => {
  const client = translationCardsClient(); const travel = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  const normal = client.addCollectionItem; const add = vi.spyOn(client, "addCollectionItem")
    .mockRejectedValueOnce(new Error("Collection update failed")).mockImplementation(normal);
  await mountSearch(client); const ui = within(selectCard("to leave"));
  fireEvent.change(ui.getByLabelText("Collection for to leave"), { target: { value: travel.id } });
  fireEvent.click(ui.getByRole("button", { name: "Save" })); await ui.findByRole("button", { name: "saved" });
  await waitFor(() => expect((ui.getByRole("button", { name: "Add to collection" }) as HTMLButtonElement).disabled).toBe(false));
  fireEvent.click(ui.getByRole("button", { name: "Add to collection" }));
  await ui.findByRole("alert"); expect(await client.getVocabulary(pair.id)).toHaveLength(1);
  fireEvent.click(ui.getByRole("button", { name: "Add to collection" })); await ui.findByRole("button", { name: "Added" });
  expect(add).toHaveBeenCalledTimes(2);
});

it("keeps relations and examples tied to the selected meaning", async () => {
  const client = translationCardsClient(); const response = translationCardsResult(); const match = response.matches[0];
  const example = { id: "owned-example", senseId: "card-sense-0", senseTranslationId: "card-translation-0-0",
    sourceSentence: "Wir gehen zum Park.", normalizedSourceSentence: "wir gehen zum park.",
    translatedSentence: "We walk to the park.", normalizedTranslatedSentence: "we walk to the park.",
    difficultyLevel: "A1", note: null, displayOrder: 0 };
  match.lexeme.senses[0].examples = [example, { ...example, id: "other-equivalent",
    senseTranslationId: "card-translation-0-1", sourceSentence: "Example for the walk equivalent" },
    { ...example, id: "foreign", senseId: "card-sense-1",
    senseTranslationId: "card-translation-1-0", sourceSentence: "Foreign sense example" }];
  match.lexeme.lexicalRelations = [{ id: "owned-relation", wordSenseId: "card-sense-0", relationType: "synonym",
    targetText: "laufen", targetLanguage: "de", targetWordId: null, targetWordLexemeId: null, targetSenseId: null, resolutionStatus: "unresolved" },
    { id: "foreign-relation", wordSenseId: "card-sense-1", relationType: "synonym", targetText: "foreign relation",
      targetLanguage: "de", targetWordId: null, targetWordLexemeId: null, targetSenseId: null, resolutionStatus: "unresolved" }];
  client.resolveDictionary = async body => ({ ...structuredClone(response), queryText: body.text });
  client.requestDictionaryDetails = async body => ({ ...body, status: "ready", requestId: null, reasonCode: null,
    match: { ...structuredClone(match), lexeme: { ...structuredClone(match.lexeme),
      senses: match.lexeme.senses.filter(s => s.id === body.wordSenseId) } } });
  const resolve = vi.spyOn(client, "resolveDictionary");
  await mountSearch(client); const ui = within(selectCard("to go"));
  await ui.findByText("Stored details are available.");
  expect(ui.getByText(example.sourceSentence)).toBeTruthy(); expect(ui.getByText(example.translatedSentence)).toBeTruthy();
  expect(ui.queryByText("Foreign sense example")).toBeNull(); expect(ui.queryByText("foreign relation")).toBeNull();
  expect(ui.queryByText("Example for the walk equivalent")).toBeNull();
  const walk = within(selectCard("to walk"));
  expect(walk.getByText("Example for the walk equivalent")).toBeTruthy();
  expect(walk.queryByText(example.sourceSentence)).toBeNull();
  fireEvent.click(ui.getByRole("button", { name: "laufen" }));
  await waitFor(() => expect(resolve).toHaveBeenCalledTimes(2));
  expect(resolve.mock.calls[1][0]).toEqual({ text: "laufen", queryLanguage: "de", learningLanguage: "de", referenceLanguage: "en" });
});

it("loads shared principal parts only after the conjugation action and reuses them across meanings", async () => {
  const client = translationCardsClient(); const details = vi.spyOn(client, "requestDictionaryDetails");
  await mountSearch(client); const first = within(selectCard("to go")); await first.findByText("Stored details are available.");
  expect(details.mock.calls.every(([r]) => r.component === "sense_details")).toBe(true);
  fireEvent.click(first.getByRole("button", { name: "Conjugation and word grammar" }));
  await waitFor(() => expect(details.mock.calls.filter(([r]) => r.selector?.section === "principal_parts")).toHaveLength(1));
  const second = within(selectCard("to leave")); await second.findByText("Stored details are available.");
  fireEvent.click(second.getByRole("button", { name: "Conjugation and word grammar" }));
  await act(async () => { await Promise.resolve(); });
  expect(details.mock.calls.filter(([r]) => r.selector?.section === "principal_parts")).toHaveLength(1);
});

it("does not create an audio player without an available URL", async () => {
  const construct = vi.fn(); vi.stubGlobal("Audio", construct); await mountSearch();
  const button = screen.getByRole("button", { name: "Play pronunciation: gehen" }) as HTMLButtonElement;
  expect(button.disabled).toBe(true); fireEvent.click(button); expect(construct).not.toHaveBeenCalled();
});

it("plays stored word audio only on request and stops it when another search starts", async () => {
  const instances: { pause: ReturnType<typeof vi.fn>; play: ReturnType<typeof vi.fn> }[] = [];
  class FakeAudio { preload = ""; src = ""; onended = null; onerror = null;
    pause = vi.fn(); play = vi.fn(async () => {}); constructor() { instances.push(this); } }
  vi.stubGlobal("Audio", FakeAudio);
  const client = translationCardsClient(); const response = translationCardsResult();
  response.matches[0].lexeme.pronunciations[0].audioUrl = "https://audio.example.test/gehen.mp3";
  client.resolveDictionary = async body => ({ ...structuredClone(response), queryText: body.text });
  await mountSearch(client); expect(instances).toHaveLength(0);
  fireEvent.click(screen.getByRole("button", { name: "Play pronunciation: gehen" }));
  await waitFor(() => expect(instances[0].play).toHaveBeenCalledOnce());
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: "gehen again" } });
  fireEvent.click(screen.getByRole("button", { name: "Search" })); await screen.findByText("Dictionary lookup completed");
  expect(instances[0].pause).toHaveBeenCalled();
});


it("loads grammar and patterns only for the selected sense after its own explicit action", async () => {
  const client = translationCardsClient(); const original = client.requestDictionaryDetails;
  const details = vi.spyOn(client, "requestDictionaryDetails").mockImplementation(async body => {
    const result = await original(body);
    return body.component === "grammar_morphology" ? { ...result, match: { ...translationCardsResult().matches[0],
      lexeme: { ...translationCardsResult().matches[0].lexeme, senses: translationCardsResult().matches[0].lexeme.senses.filter(s => s.id === body.wordSenseId) } },
      grammarSection: { classification: [], principalParts: [], activeParadigms: [],
      senseValency: [{ senseRef: "opaque_selected_sense", assessmentStatus: "known", transitivity: "intransitive",
        auxiliaries: ["sein"], complements: [{kind: "adverbial", requirement: "optional", case: null, preposition: null, pattern: "zu Fuß gehen"}], note: null }] } } : result;
  });
  await mountSearch(client); const ui = within(selectCard("to go")); await ui.findByText("Stored details are available.");
  expect(details.mock.calls).toHaveLength(1);
  fireEvent.click(ui.getByRole("button", { name: "Grammar for this meaning" }));
  expect(await ui.findByText("zu Fuß gehen")).toBeTruthy();
  expect(details.mock.calls[1][0]).toEqual({wordLexemeId: "lexeme-a", wordSenseId: "card-sense-0",
    referenceLanguage: "en", component: "grammar_morphology", selector: {section: "sense_valency"}});
  expect(document.getElementById("panel-lexeme-a-card-sense-1")).toBeNull();
});

it("discards old open panels and delayed detail data when a new search starts", async () => {
  const client = translationCardsClient(); const original = client.requestDictionaryDetails;
  let release!: () => void;
  client.requestDictionaryDetails = async body => { await new Promise<void>(resolve => { release = resolve; }); return original(body); };
  await mountSearch(client); selectCard("to go");
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: "another word" } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  await screen.findByText("Dictionary lookup completed");
  expect(document.getElementById("panel-lexeme-a-card-sense-0")).toBeNull();
  await act(async () => { release(); await Promise.resolve(); });
  expect(document.getElementById("panel-lexeme-a-card-sense-0")).toBeNull();
  expect(screen.queryByRole("button", { name: "Save" })).toBeNull();
});


it("keeps compact navigation settings keyboard accessible and restores focus on Escape", async () => {
  await mountSearch();
  const nav = within(screen.getByRole("navigation", { name: "LexiLoop navigation" }));
  const toggle = nav.getByRole("button", { name: "Settings" });
  expect(toggle.getAttribute("aria-expanded")).toBe("false"); fireEvent.click(toggle);
  expect(toggle.getAttribute("aria-expanded")).toBe("true");
  const select = nav.getByLabelText("UI language"); select.focus(); fireEvent.keyDown(select, { key: "Escape" });
  expect(toggle.getAttribute("aria-expanded")).toBe("false"); expect(document.activeElement).toBe(toggle);
});


it("switches equivalents within one sense without duplicate work and saves only the selected translation", async () => {
  const client = translationCardsClient(); const original = client.requestDictionaryDetails;
  let release!: () => void;
  const details = vi.spyOn(client, "requestDictionaryDetails").mockImplementation(body =>
    new Promise(resolve => { release = () => { void original(body).then(resolve); }; }));
  const save = vi.spyOn(client, "saveMeaning");
  await mountSearch(client);
  const panel = selectCard("to go");
  selectCard("to walk");
  expect(document.querySelectorAll(".meaning-detail-panel")).toHaveLength(1);
  expect(within(panel.querySelector("summary")!).getByText("to walk")).toBeTruthy();
  expect(panel.querySelector("summary")?.textContent).not.toContain("to go");
  expect(details).toHaveBeenCalledTimes(1);
  expect(screen.getByRole("button", { name: "Open details for to walk" }).getAttribute("aria-expanded")).toBe("true");
  expect(screen.getByRole("button", { name: "Open details for to go" }).getAttribute("aria-expanded")).toBe("false");
  await act(async () => { release(); });
  const selected = within(panel); await selected.findByText("Stored details are available.");
  expect(selected.getAllByRole("button", { name: "Save" })).toHaveLength(1);
  expect(selected.queryByLabelText("Collection for to go")).toBeNull();
  fireEvent.click(selected.getByRole("button", { name: "Save" }));
  await selected.findByRole("button", { name: "saved" });
  expect(save).toHaveBeenCalledWith({ languagePairId: pair.id, senseTranslationId: "card-translation-0-1" });
  selectCard("to go"); await act(async () => { await Promise.resolve(); });
  expect(details).toHaveBeenCalledTimes(1);
  expect(within(panel).getByRole("button", { name: "Save" })).toBeTruthy();
  expect(within(panel).queryByRole("button", { name: "saved" })).toBeNull();
});
