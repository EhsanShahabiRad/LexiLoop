import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";
import { user } from "./workspaceFixtures";
import { translationCardsClient, translationCardsResult } from "./translationCardsFixture";

beforeEach(async () => { await i18n.changeLanguage("en"); });
async function searchCards(client = translationCardsClient()) {
  render(<ThemeProvider><App user={user} client={client} onSignOut={() => {}} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: "gehen" } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  await screen.findByText("Dictionary lookup completed");
  return client;
}

it("keeps summary cards limited to POS, definition, translation and detail selection", async () => {
  const client = translationCardsClient();
  const response = translationCardsResult();
  response.matches[0].lexeme.senses[0].registerLabel = "formal register";
  response.matches[0].lexeme.senses[0].domainLabel = "special domain";
  response.matches[0].lexeme.senses[0].translations[0].usageNote = "extra usage";
  response.matches[0].lexeme.senses[0].translations[0].registerLabel = "translation register";
  client.resolveDictionary = async () => response;
  const save = vi.spyOn(client, "saveMeaning"); const details = vi.spyOn(client, "requestDictionaryDetails");
  await searchCards(client);
  const cards = screen.getAllByRole("region", { name: "Verb" });
  expect(cards).toHaveLength(5);
  const first = within(cards[0]); const walk = within(cards[1]); const work = within(cards[3]);
  expect(first.getByRole("heading", { level: 4, name: "Verb" })).toBeTruthy();
  expect(first.getByText("to move to a place, on foot in this use")).toBeTruthy();
  expect(first.queryByText("sich zu Fuß fortbewegen")).toBeNull();
  expect(first.getByText("to go")).toBeTruthy(); expect(first.queryByText("to walk")).toBeNull();
  expect(walk.getByText("to walk")).toBeTruthy(); expect(walk.queryByText("to go")).toBeNull();
  expect(walk.getByText("to travel on foot by taking steps")).toBeTruthy();
  expect(first.queryByText("to leave")).toBeNull();
  expect(work.getByText("to work")).toBeTruthy(); expect(work.queryByText("to function")).toBeNull();
  expect(within(cards[4]).getByText("to function")).toBeTruthy();
  for (const card of cards) {
    expect(within(card).getAllByRole("button")).toHaveLength(1);
    expect(card.querySelectorAll(".dictionary-meaning-card")).toHaveLength(1);
    expect(card.querySelector("details")).toBeNull();
    expect(card.querySelector("small")).toBeNull();
  }
  expect(screen.queryByText("Meaning 1")).toBeNull();
  expect(first.queryByText("formal register")).toBeNull(); expect(first.queryByText("special domain")).toBeNull();
  expect(first.queryByText("extra usage")).toBeNull(); expect(first.queryByText("translation register")).toBeNull();
  expect(save).not.toHaveBeenCalled(); expect(details).not.toHaveBeenCalled();
});

it("uses the POS code and starts details only on explicit card selection", async () => {
  const client = translationCardsClient(); const response = translationCardsResult();
  response.matches[0].lexeme.partOfSpeechName = null;
  client.resolveDictionary = async () => response;
  const details = vi.spyOn(client, "requestDictionaryDetails");
  await searchCards(client);
  const cards = screen.getAllByRole("region", { name: "verb" });
  expect(cards).toHaveLength(5);
  expect(details).not.toHaveBeenCalled();
  fireEvent.click(within(cards[0]).getByRole("button", { name: "Open details for to go" }));
  await waitFor(() => expect(details).toHaveBeenCalledTimes(1));
});
