import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import App from "../src/App";
import { ReviewTab } from "../src/features/learning/ReviewTab";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";
import { ApiError } from "../src/api/transport";
import type { LeitnerDeckDto } from "../src/api/types";
import { fixtureClient, otherPair, pair, result, user } from "./workspaceFixtures";

const dueDeck = (): LeitnerDeckDto => ({ totalCount: 1, dueCount: 1, reviewedCount: 0, correctCount: 0, incorrectCount: 0,
  boxes: [1, 2, 3, 4, 5].map(box => ({ box, count: box === 1 ? 1 : 0 })),
  cards: [{ userMeaningId: "meaning-a", senseTranslationId: "translation-a", wordText: "gehen", translationText: "go",
    referenceDefinition: "To move from one place to another.", partOfSpeechName: "Verb", leitnerBox: 1, reviewCount: 0, nextReviewAtUtc: null }] });
const doneDeck = (): LeitnerDeckDto => ({ ...dueDeck(), dueCount: 0, reviewedCount: 1, correctCount: 1, cards: [] });
beforeEach(async () => { await i18n.changeLanguage("en"); });

it("reveals only the selected saved answer and grades once before reading persisted progress", async () => {
  const client = fixtureClient(); const read = vi.spyOn(client, "getLeitnerDeck").mockResolvedValueOnce(dueDeck()).mockResolvedValue(doneDeck());
  let release!: () => void;
  const submit = vi.spyOn(client, "submitLeitnerReview").mockImplementation(async () => {
    await new Promise<void>(resolve => { release = resolve; });
    return { leitnerBox: 2, reviewCount: 1, nextReviewAtUtc: "2026-12-15T10:00:00Z" };
  });
  render(<ReviewTab pair={pair} client={client} />);
  await screen.findByRole("heading", { name: "gehen" });
  const card = within(screen.getByRole("article", { name: "Review card" }));
  expect(card.getByText("Verb")).toBeTruthy();
  expect(card.queryByText("Box 1")).toBeNull();
  expect(card.queryByText("Recall the English translation.")).toBeNull();
  expect(screen.queryByText("go", { exact: true })).toBeNull();
  expect(screen.queryByText("To move from one place to another.")).toBeNull();
  expect(screen.queryByRole("button", { name: "Remembered" })).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Show answer" }));
  expect(screen.getByText("go", { exact: true })).toBeTruthy();
  expect(screen.getByText("To move from one place to another.").closest(".review-answer")).toBeTruthy();
  fireEvent.click(screen.getByRole("button", { name: "Remembered" }));
  fireEvent.click(screen.getByRole("button", { name: "Remembered" }));
  expect(submit).toHaveBeenCalledTimes(1);
  expect(submit).toHaveBeenCalledWith("meaning-a", { languagePairId: pair.id, expectedReviewCount: 0, wasCorrect: true }, expect.any(AbortSignal));
  await act(async () => { release(); });
  await screen.findByText("Review complete"); expect(read).toHaveBeenCalledTimes(2);
  expect(screen.getByText("100%")).toBeTruthy(); expect(screen.getByText("Reviewed this session: 1")).toBeTruthy();
});

it("sends an explicit incorrect grade without generating dictionary data", async () => {
  const client = fixtureClient(); vi.spyOn(client, "getLeitnerDeck").mockResolvedValueOnce(dueDeck()).mockResolvedValue(doneDeck());
  const submit = vi.spyOn(client, "submitLeitnerReview").mockResolvedValue({ leitnerBox: 1, reviewCount: 1, nextReviewAtUtc: "2026-12-13T10:00:00Z" });
  const ai = vi.spyOn(client, "requestDictionaryDetails"); const resolve = vi.spyOn(client, "resolveDictionary");
  render(<ReviewTab pair={pair} client={client} />); fireEvent.click(await screen.findByRole("button", { name: "Show answer" }));
  fireEvent.click(screen.getByRole("button", { name: "Again" })); await screen.findByText("Review complete");
  expect(submit.mock.calls[0][1].wasCorrect).toBe(false); expect(ai).not.toHaveBeenCalled(); expect(resolve).not.toHaveBeenCalled();
});

it.each([409, 503])("requires an explicit queue reload after a %s response", async status => {
  const client = fixtureClient(); vi.spyOn(client, "getLeitnerDeck").mockResolvedValue(dueDeck());
  const submit = vi.spyOn(client, "submitLeitnerReview").mockRejectedValue(new ApiError(status, "private provider details"));
  render(<ReviewTab pair={pair} client={client} />); fireEvent.click(await screen.findByRole("button", { name: "Show answer" }));
  fireEvent.click(screen.getByRole("button", { name: "Remembered" }));
  await screen.findByText(status === 409 ? "This card has changed or is no longer due. Reload the queue." : "Could not confirm the review. Reload the queue before continuing.");
  expect((screen.getByRole("button", { name: "Remembered" }) as HTMLButtonElement).disabled).toBe(true);
  expect(screen.queryByText("private provider details")).toBeNull(); expect(submit).toHaveBeenCalledTimes(1);
  fireEvent.click(screen.getByRole("button", { name: "Reload review queue" }));
  await screen.findByRole("button", { name: "Show answer" });
});

it("distinguishes empty Leitner from an existing collection with no due cards and recovers read errors", async () => {
  const client = fixtureClient(); const read = vi.spyOn(client, "getLeitnerDeck").mockRejectedValueOnce(new Error("unavailable"))
    .mockResolvedValueOnce({ ...doneDeck(), totalCount: 0 }).mockResolvedValue(doneDeck());
  render(<ReviewTab pair={pair} client={client} />); await screen.findByText("Could not load review cards. Try again.");
  fireEvent.click(screen.getByRole("button", { name: "Reload review queue" })); await screen.findByText("No words in Leitner yet.");
  fireEvent.click(screen.getByRole("button", { name: "Reload review queue" })); await screen.findByText("No cards due right now.");
  expect(read).toHaveBeenCalledTimes(3);
});

it("drops a late read when the active pair changes", async () => {
  const client = fixtureClient(); let release!: (deck: LeitnerDeckDto) => void;
  vi.spyOn(client, "getLeitnerDeck").mockImplementation(async id => id === pair.id
    ? new Promise(resolve => { release = resolve; }) : { ...doneDeck(), totalCount: 0 });
  const view = render(<ReviewTab pair={pair} client={client} />);
  view.rerender(<ReviewTab pair={otherPair} client={client} />); await screen.findByText("No words in Leitner yet.");
  await act(async () => { release(dueDeck()); }); expect(screen.queryByRole("heading", { name: "gehen" })).toBeNull();
});

it("connects a dictionary save to the enabled Review tab without including a custom-only save", async () => {
  const client = fixtureClient();
  vi.spyOn(client, "getLeitnerDeck").mockImplementation(async () => {
    const members = await client.getCollectionItems("leitner");
    return members.length ? dueDeck() : { ...doneDeck(), totalCount: 0 };
  });
  render(<ThemeProvider><App user={user} onSignOut={() => {}} client={client} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: "geht" } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  await screen.findByText("to go", { selector: "strong > bdi" });
  fireEvent.click(screen.getByRole("button", { name: "Open details for to go" }));
  fireEvent.click(await screen.findByRole("button", { name: "Save to Leitner" })); await screen.findByText("Saved to Leitner");
  fireEvent.click(within(screen.getByRole("navigation", { name: "LexiLoop features" })).getByRole("button", { name: "Review" }));
  await screen.findByRole("heading", { name: "gehen" });
  expect((await client.getCollectionItems("leitner"))).toHaveLength(1);
});

it("renders review in RTL with language-tagged lexical content", async () => {
  await i18n.changeLanguage("ar"); const client = fixtureClient(); vi.spyOn(client, "getLeitnerDeck").mockResolvedValue(dueDeck());
  render(<ReviewTab pair={pair} client={client} />);
  await waitFor(() => expect(document.documentElement.dir).toBe("rtl"));
  expect((await screen.findByRole("heading", { name: "gehen" })).getAttribute("lang")).toBe("de");
});

it("shows five actual box counts, current-box indicator, card position and stored IPA", async () => {
  const client = fixtureClient(); vi.spyOn(client, "getLeitnerDeck").mockResolvedValue(dueDeck());
  const lookup = vi.spyOn(client, "lookupDictionary");
  render(<ReviewTab pair={pair} client={client} />);
  await screen.findByText("/ˈɡeːən/");
  const boxes = within(screen.getByRole("list", { name: "Leitner boxes" }));
  expect(boxes.getAllByRole("listitem")).toHaveLength(5);
  expect(boxes.getByLabelText("Box 1: 1").getAttribute("aria-current")).toBe("step");
  expect(screen.getByLabelText("Card 1 of 1").textContent).toBe("1 / 1");
  expect(lookup).toHaveBeenCalledWith("de", "en", "gehen", pair.id);
  expect((screen.getByRole("button", { name: "Play pronunciation: gehen" }) as HTMLButtonElement).disabled).toBe(true);
});

it("does not borrow pronunciation from another saved translation", async () => {
  const client = fixtureClient(); vi.spyOn(client, "getLeitnerDeck").mockResolvedValue(dueDeck());
  const foreign = structuredClone(result); foreign.matches[0].lexeme.senses[0].translations[0].id = "another-translation";
  vi.spyOn(client, "lookupDictionary").mockResolvedValue({ queryText: "gehen", sourceLanguage: "de", targetLanguage: "en", isCached: true, found: true, matches: foreign.matches });
  render(<ReviewTab pair={pair} client={client} />);
  fireEvent.click(await screen.findByRole("button", { name: "Show answer" }));
  expect(screen.getByText("go", { exact: true })).toBeTruthy(); expect(screen.queryByText("/ˈɡeːən/")).toBeNull();
});

it("keeps review available when optional cached pronunciation cannot be read", async () => {
  const client = fixtureClient(); vi.spyOn(client, "getLeitnerDeck").mockResolvedValue(dueDeck());
  vi.spyOn(client, "lookupDictionary").mockRejectedValue(new Error("unavailable"));
  render(<ReviewTab pair={pair} client={client} />);
  await screen.findByRole("button", { name: "Show answer" });
  expect(screen.queryByText("Could not load review cards. Try again.")).toBeNull();
});

it("confirms membership-only removal and preserves the personal meaning in other collections", async () => {
  const client = fixtureClient();
  const saved = await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "translation-a" });
  const custom = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  await client.addCollectionItem(custom.id, saved.id);
  const deck = dueDeck(); deck.cards[0].userMeaningId = saved.id;
  vi.spyOn(client, "getLeitnerDeck").mockResolvedValueOnce(deck).mockResolvedValue({ ...doneDeck(), totalCount: 0 });
  const remove = vi.spyOn(client, "removeCollectionItem"); const globalRemove = vi.spyOn(client, "removeUserMeaning");
  render(<ReviewTab pair={pair} client={client} />);
  fireEvent.click(await screen.findByRole("button", { name: "Remove from Leitner" }));
  expect(remove).not.toHaveBeenCalled(); fireEvent.click(screen.getByRole("button", { name: "Cancel" }));
  expect(remove).not.toHaveBeenCalled(); fireEvent.click(screen.getByRole("button", { name: "Remove from Leitner" }));
  fireEvent.click(screen.getByRole("button", { name: "Remove" }));
  await screen.findByText("No words in Leitner yet.");
  expect(remove).toHaveBeenCalledWith("leitner", saved.id); expect(globalRemove).not.toHaveBeenCalled();
  expect(await client.getVocabulary(pair.id)).toHaveLength(1); expect(await client.getCollectionItems(custom.id)).toHaveLength(1);
});

it("requires a fresh read after an unconfirmed removal", async () => {
  const client = fixtureClient(); vi.spyOn(client, "getLeitnerDeck").mockResolvedValue(dueDeck());
  const remove = vi.spyOn(client, "removeCollectionItem").mockRejectedValue(new Error("unavailable"));
  render(<ReviewTab pair={pair} client={client} />);
  fireEvent.click(await screen.findByRole("button", { name: "Remove from Leitner" }));
  fireEvent.click(screen.getByRole("button", { name: "Remove" }));
  await screen.findByText("Could not confirm removal. Reload the review queue."); expect(remove).toHaveBeenCalledTimes(1);
  expect((screen.getByRole("button", { name: "Show answer" }) as HTMLButtonElement).disabled).toBe(true);
  fireEvent.click(screen.getByRole("button", { name: "Reload review queue" }));
  await screen.findByRole("button", { name: "Show answer" });
});

it("refreshes the existing Leitner list after removing a review card", async () => {
  const client = fixtureClient(); const saved = await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "translation-a" });
  const deck = dueDeck(); deck.cards[0].userMeaningId = saved.id;
  vi.spyOn(client, "getLeitnerDeck").mockResolvedValueOnce(deck).mockResolvedValue({ ...doneDeck(), totalCount: 0 });
  render(<ThemeProvider><App user={user} onSignOut={() => {}} client={client} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary"); const nav = within(screen.getByRole("navigation", { name: "LexiLoop features" }));
  fireEvent.click(nav.getByRole("button", { name: "Leitner" })); await screen.findByText("1 item");
  fireEvent.click(nav.getByRole("button", { name: "Review" }));
  fireEvent.click(await screen.findByRole("button", { name: "Remove from Leitner" }));
  fireEvent.click(screen.getByRole("button", { name: "Remove" })); await screen.findByText("No words in Leitner yet.");
  fireEvent.click(nav.getByRole("button", { name: "Leitner" })); await screen.findByText("0 items");
  expect(await client.getVocabulary(pair.id)).toHaveLength(1);
});
