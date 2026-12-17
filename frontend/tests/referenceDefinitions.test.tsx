import { act, render, renderHook, screen, within } from "@testing-library/react";
import { useRef, useState, type ComponentProps } from "react";
import { beforeEach, expect, it, vi } from "vitest";
import { DictionaryTab } from "../src/features/dictionary/DictionaryTab";
import { useDictionaryDetails } from "../src/features/dictionary/hooks/useDictionaryDetails";
import type { DictionaryDetailsRequest, DictionaryResolutionResultDto } from "../src/api/types";
import { i18n } from "../src/i18n";
import { pair, fixtureClient } from "./workspaceFixtures";
import { translationCardsResult } from "./translationCardsFixture";

beforeEach(async () => { await i18n.changeLanguage("en"); });
function props(value = translationCardsResult()): ComponentProps<typeof DictionaryTab> {
  return { pair, onSearchWord: vi.fn(), actions: { vocabulary: [], savingIds: [], canSave: true, save: vi.fn(async () => true),
    collections: [], collectionsBusy: false, collectionsStatus: "ready", collectionMessage: "",
    createCollection: vi.fn(async () => null), reloadCollections: vi.fn(async () => {}),
    readCollectionItems: vi.fn(async () => []), removeFromCollection: vi.fn(async () => true) }, lookupResult: value, lookupText: value.queryText, queryLanguage: "de", hasLookupAttempted: true,
    detailStates: {}, loadDetails: vi.fn(), moreStatus: "idle", loadMore: vi.fn(), recentSearches: [], historyUnavailable: false,
    status: "idle", message: "",
    onLookupTextChange: vi.fn(), onQueryLanguageChange: vi.fn(), onLookup: vi.fn(), onRecentSearch: vi.fn(),
    onRemoveRecent: vi.fn(), onClearRecent: vi.fn(), onBackToHome: vi.fn() };
}

it("keeps three senses with the same equivalent distinct and shows only their reference definitions", () => {
  const value = translationCardsResult();
  const meanings = ["to exist or be present", "to be in a particular place or condition", "to have a particular quality or identity"];
  value.matches[0].lexeme.senses.forEach((s, i) => { s.referenceDefinition = { languageCode: "en", text: meanings[i] };
    s.translations = [{ ...s.translations[0], translationText: "be", referenceDefinition: { languageCode: "en", text: meanings[i] } }]; });
  const p = props(value); render(<DictionaryTab {...p} />);
  meanings.forEach((text, i) => { const card = within(screen.getAllByRole("region", { name: "Verb" })[i]);
    expect(card.getByText(text)).toBeTruthy(); expect(card.getByText("be")).toBeTruthy();
    expect(card.queryByText(value.matches[0].lexeme.senses[i].definitionText!)).toBeNull(); });
  expect(p.loadDetails).not.toHaveBeenCalled();
});

it.each(["missing", "pending", "needs_review", "unavailable"] as const)("keeps translations visible when definition is %s", status => {
  const value = translationCardsResult(); const sense = value.matches[0].lexeme.senses[0];
  sense.translations.forEach(t => { t.referenceDefinition = null; t.referenceDefinitionStatus = status; });
  const p = props(value); render(<DictionaryTab {...p} />); const card = within(screen.getAllByRole("region", { name: "Verb" })[0]);
  expect(card.queryByText(sense.definitionText!)).toBeNull(); expect(card.getByText("to go")).toBeTruthy();
  expect(card.getByText(i18n.t("dictionary.definition." + status))).toBeTruthy();
  expect(card.getAllByRole("button")).toHaveLength(1);
  expect(p.loadDetails).not.toHaveBeenCalled();
});

it("does not fetch missing definitions before a summary is selected", () => {
  const value = translationCardsResult(); value.matches[0].lexeme.senses[1].translations[0].referenceDefinition = null;
  value.matches[0].lexeme.senses[1].translations[0].referenceDefinitionStatus = "missing";
  const p = props(value); render(<DictionaryTab {...p} />);
  const card = screen.getByRole("button", { name: "Open details for to leave" }).closest("section")!;
  expect(within(card).getByText("Definition is not available yet.")).toBeTruthy();
  expect(card.querySelector("details")).toBeNull();
  expect(p.loadDetails).not.toHaveBeenCalled();
});

it("UI and query language changes do not choose definition language, while reference changes do", async () => {
  const value = translationCardsResult(); const p = props(value); const view = render(<DictionaryTab {...p} />);
  await act(async () => { await i18n.changeLanguage("de"); });
  view.rerender(<DictionaryTab {...p} queryLanguage="en" />);
  expect(screen.getAllByText("to move to a place, on foot in this use")).toHaveLength(1); expect(p.loadDetails).not.toHaveBeenCalled();
  const french = structuredClone(value); french.referenceLanguage = "fr";
  view.rerender(<DictionaryTab {...p} lookupResult={french} />);
  expect(screen.queryByText("to move to a place, on foot in this use")).toBeNull();
  french.matches[0].lexeme.senses[0].translations[0].referenceDefinition = { languageCode: "fr", text: "se déplacer à pied" };
  view.rerender(<DictionaryTab {...p} lookupResult={french} />);
  expect(screen.getAllByText("se déplacer à pied")).toHaveLength(1); expect(p.loadDetails).not.toHaveBeenCalled();
});

it("rejects a foreign-reference definition in a selected details response", async () => {
  const client = fixtureClient(); const value = translationCardsResult(); const sense = value.matches[0].lexeme.senses[0];
  const request: DictionaryDetailsRequest = { wordLexemeId: "lexeme-a", wordSenseId: sense.id, referenceLanguage: "en", component: "sense_details", selector: null };
  const match = structuredClone(value.matches[0]); match.lexeme.senses = [{ ...sense, referenceDefinition: { languageCode: "fr", text: "texte étranger" } }];
  vi.spyOn(client, "requestDictionaryDetails").mockResolvedValue({ ...request, status: "ready", requestId: null, reasonCode: null, match });
  const hook = renderHook(() => { const epoch = useRef(0); const [result, setResult] = useState<DictionaryResolutionResultDto | null>(value);
    return { ...useDictionaryDetails(client, epoch, setResult), result }; });
  await act(async () => { await hook.result.current.loadDetails(request); });
  expect(Object.values(hook.result.current.detailStates)[0].status).toBe("unavailable");
  expect(hook.result.current.result!.matches[0].lexeme.senses[0].referenceDefinition!.languageCode).toBe("en");
});


it("keeps a legacy missing definition retryable by the feature API until ready", async () => {
  const initial = translationCardsResult(); const selected = structuredClone(initial.matches[0]);
  selected.lexeme.senses = [structuredClone(selected.lexeme.senses[1])];
  delete selected.lexeme.senses[0].translations[0].referenceDefinition; delete selected.lexeme.senses[0].translations[0].referenceDefinitionStatus;
  const client = fixtureClient();
  const body: DictionaryDetailsRequest = { wordLexemeId: selected.lexeme.id, wordSenseId: selected.lexeme.senses[0].id,
    referenceLanguage: "en", component: "sense_details", selector: null };
  const complete = structuredClone(selected);
  complete.lexeme.senses[0].translations[0].referenceDefinition = { languageCode: "en", text: "to depart from a place" };
  complete.lexeme.senses[0].translations[0].referenceDefinitionStatus = "ready";
  const fetch = vi.spyOn(client, "requestDictionaryDetails")
    .mockResolvedValueOnce({ ...body, status: "ready", requestId: null, reasonCode: null, match: selected })
    .mockResolvedValue({ ...body, status: "ready", requestId: null, reasonCode: null, match: complete });
  const hook = renderHook(() => { const epoch = useRef(0);
    const [value, setValue] = useState<DictionaryResolutionResultDto | null>(initial);
    return { ...useDictionaryDetails(client, epoch, setValue), value }; });
  expect(fetch).not.toHaveBeenCalled();
  await act(async () => { await hook.result.current.loadDetails(body); });
  expect(Object.values(hook.result.current.detailStates)[0].status).toBe("partial");
  await act(async () => { await hook.result.current.loadDetails(body); });
  expect(hook.result.current.value!.matches[0].lexeme.senses[1].translations[0].referenceDefinition!.text).toBe("to depart from a place");
  await act(async () => { await hook.result.current.loadDetails(body); });
  expect(fetch).toHaveBeenCalledTimes(2); fetch.mock.calls.forEach(([request]) => expect(request).toEqual(body));
});

it.each([["missing", "partial"], ["pending", "pending"], ["needs_review", "needs_review"], ["unavailable", "unavailable"]] as const)(
  "keeps a ready detail envelope honest when the definition is %s", async (definitionStatus, expectedStatus) => {
    const client = fixtureClient(); const initial = translationCardsResult();
    const selected = structuredClone(initial.matches[0]);
    selected.lexeme.senses = [{ ...selected.lexeme.senses[0], translations: selected.lexeme.senses[0].translations.map(t=>({ ...t, referenceDefinition: null, referenceDefinitionStatus: definitionStatus })) }];
    const request: DictionaryDetailsRequest = { wordLexemeId: selected.lexeme.id, wordSenseId: selected.lexeme.senses[0].id,
      referenceLanguage: "en", component: "sense_details", selector: null };
    const fetch = vi.spyOn(client, "requestDictionaryDetails").mockResolvedValue({ ...request, status: "ready",
      requestId: null, reasonCode: null, match: selected });
    const hook = renderHook(() => { const epoch = useRef(0);
      const [value, setValue] = useState<DictionaryResolutionResultDto | null>(initial);
      return useDictionaryDetails(client, epoch, setValue); });
    expect(fetch).not.toHaveBeenCalled();
    await act(async () => { await hook.result.current.loadDetails(request); });
    expect(Object.values(hook.result.current.detailStates)[0].status).toBe(expectedStatus);
    expect(fetch).toHaveBeenCalledTimes(1);
  });


it("never substitutes a legacy shared definition or a sibling equivalent definition", () => {
  const value=translationCardsResult(); const sense=value.matches[0].lexeme.senses[0];
  sense.translations[0].referenceDefinition=null; sense.translations[0].referenceDefinitionStatus="missing";
  render(<DictionaryTab {...props(value)} />);
  const go=within(screen.getByRole("button",{name:"Open details for to go"}).closest("section")!);
  const walk=within(screen.getByRole("button",{name:"Open details for to walk"}).closest("section")!);
  expect(go.getByText("Definition is not available yet.")).toBeTruthy();
  expect(go.queryByText(sense.referenceDefinition!.text)).toBeNull();
  expect(go.queryByText(sense.translations[1].referenceDefinition!.text)).toBeNull();
  expect(walk.getByText(sense.translations[1].referenceDefinition!.text)).toBeTruthy();
});
