import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";
import { pair, user } from "./workspaceFixtures";
import { translationCardsClient } from "./translationCardsFixture";

beforeEach(async () => { await i18n.changeLanguage("en"); });
async function mount(client = translationCardsClient()) {
  render(<ThemeProvider><App user={user} client={client} onSignOut={() => {}} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary");
  fireEvent.change(screen.getByLabelText("Text"), { target: { value: "gehen" } });
  fireEvent.click(screen.getByRole("button", { name: "Search" }));
  await screen.findByText("Dictionary lookup completed");
}
function selectDetails(text = "to leave") {
  fireEvent.click(screen.getByRole("button", { name: "Open details for " + text }));
  return within(document.querySelector(".meaning-detail-panel")! as HTMLElement);
}
async function green(name = "Save to Leitner") {
  const button = await screen.findByRole("button", { name });
  await waitFor(() => expect((button as HTMLButtonElement).disabled).toBe(false));
  return button;
}
function pick() {
  const button = screen.getByRole("button", { name: "Choose collections" });
  button.focus(); fireEvent.click(button);
  return within(screen.getByRole("dialog", { name: "Choose collections" }));
}
async function checkbox(ui: ReturnType<typeof within>, name: string) {
  const input = await ui.findByRole("checkbox", { name }) as HTMLInputElement;
  await waitFor(() => expect(input.disabled).toBe(false));
  return input;
}

it("loads the real Leitner check, removes only membership and can add the same saved identity again", async () => {
  const client = translationCardsClient();
  const saved = await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0" });
  const save = vi.spyOn(client, "saveMeaning"); const remove = vi.spyOn(client, "removeCollectionItem");
  const removeVocabulary = vi.spyOn(client, "removeUserMeaning"); const details = vi.spyOn(client, "requestDictionaryDetails");
  await mount(client); expect(screen.queryByRole("button", { name: "Remove from Leitner" })).toBeNull();
  selectDetails(); const button = await green("Remove from Leitner");
  expect(button.getAttribute("aria-pressed")).toBe("true"); expect(button.getAttribute("title")).toBe("Remove from Leitner");
  expect(save).not.toHaveBeenCalled(); fireEvent.click(button); await screen.findByText("Removed from Leitner");
  expect(remove).toHaveBeenCalledWith("leitner", saved.id);
  const add = await green(); expect(add.getAttribute("aria-pressed")).toBe("false");
  expect(add.getAttribute("title")).toBe("Save to Leitner"); expect(await client.getCollectionItems("leitner")).toHaveLength(0);
  fireEvent.click(add); await screen.findByText("Saved to Leitner"); await green("Remove from Leitner");
  expect(save).toHaveBeenCalledWith({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0" });
  expect((await client.getCollectionItems("leitner"))[0].userMeaningId).toBe(saved.id);
  expect(await client.getVocabulary(pair.id)).toHaveLength(1); expect(removeVocabulary).not.toHaveBeenCalled();
  expect(details).toHaveBeenCalledTimes(1);
});

it("checks each actual collection independently and unchecks only the chosen membership while keeping the popup open", async () => {
  const client = translationCardsClient();
  const travel = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  const work = await client.createCollection({ languagePairId: pair.id, name: "Work" });
  const saved = await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0", collectionId: travel.id });
  const remove = vi.spyOn(client, "removeCollectionItem"); await mount(client); selectDetails();
  expect((await green()).getAttribute("aria-pressed")).toBe("false");
  const ui = pick(); expect(ui.queryByRole("checkbox", { name: "Leitner" })).toBeNull();
  const travelBox = await checkbox(ui, "Travel"), workBox = await checkbox(ui, "Work");
  expect(travelBox.checked).toBe(true); expect(workBox.checked).toBe(false);
  fireEvent.click(workBox); await waitFor(() => expect(workBox.checked).toBe(true)); await checkbox(ui, "Travel");
  expect(screen.getByRole("dialog")).toBeTruthy(); fireEvent.click(travelBox);
  await waitFor(() => expect(travelBox.checked).toBe(false));
  expect(remove).toHaveBeenCalledWith(travel.id, saved.id);
  expect(await client.getCollectionItems(travel.id)).toHaveLength(0);
  expect((await client.getCollectionItems(work.id))[0].userMeaningId).toBe(saved.id);
  expect(await client.getCollectionItems("leitner")).toHaveLength(0);
  expect(await client.getVocabulary(pair.id)).toHaveLength(1);
});

it("creates an unchecked collection and saves only when its checkbox is checked", async () => {
  const client = translationCardsClient(); const save = vi.spyOn(client, "saveMeaning");
  await mount(client); selectDetails("to walk"); const ui = pick();
  expect(ui.getByText("No other collections yet.")).toBeTruthy();
  fireEvent.click(ui.getByRole("button", { name: "Create a new collection" }));
  fireEvent.change(ui.getByLabelText("Name"), { target: { value: "Daily practice" } });
  fireEvent.click(ui.getByRole("button", { name: "Create Collection" }));
  const input = await checkbox(ui, "Daily practice"); expect(input.checked).toBe(false); expect(save).not.toHaveBeenCalled();
  fireEvent.click(input); await waitFor(() => expect(input.checked).toBe(true));
  const target = (await client.getCollections(pair.id)).find(c => c.name === "Daily practice")!;
  expect((await client.getCollectionItems(target.id))[0].senseTranslationId).toBe("card-translation-0-1");
});

it("retains confirmed checks on failed removal and supports explicit retry", async () => {
  const client = translationCardsClient(); const travel = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0", collectionId: travel.id });
  const normal = client.removeCollectionItem; const remove = vi.spyOn(client, "removeCollectionItem").mockRejectedValueOnce(new Error("Offline")).mockImplementation(normal);
  await mount(client); selectDetails(); const ui = pick(); const input = await checkbox(ui, "Travel");
  fireEvent.click(input); await ui.findByRole("alert"); await checkbox(ui, "Travel"); expect(input.checked).toBe(true);
  expect(await client.getCollectionItems(travel.id)).toHaveLength(1); fireEvent.click(input);
  await waitFor(() => expect(input.checked).toBe(false)); expect(remove).toHaveBeenCalledTimes(2);
  expect(await client.getVocabulary(pair.id)).toHaveLength(1);
});

it("keeps creation errors in the popup and lets the user correct the name", async () => {
  const client = translationCardsClient(); await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  await mount(client); selectDetails(); const ui = pick(); fireEvent.click(ui.getByRole("button", { name: "Create a new collection" }));
  fireEvent.change(ui.getByLabelText("Name"), { target: { value: "Travel" } });
  fireEvent.click(ui.getByRole("button", { name: "Create Collection" })); await ui.findByRole("alert");
  fireEvent.change(ui.getByLabelText("Name"), { target: { value: "Work" } });
  fireEvent.click(ui.getByRole("button", { name: "Create Collection" })); await checkbox(ui, "Work");
  expect(await client.getVocabulary(pair.id)).toHaveLength(0);
});

it("traps keyboard focus, closes without saving and restores trigger focus", async () => {
  const client = translationCardsClient(); const save = vi.spyOn(client, "saveMeaning"); await mount(client); selectDetails();
  const trigger = screen.getByRole("button", { name: "Choose collections" });
  const ui = pick(); const dialog = screen.getByRole("dialog"); expect(document.activeElement).toBe(dialog);
  fireEvent.keyDown(dialog, { key: "Tab", shiftKey: true });
  expect(document.activeElement).toBe(ui.getByRole("button", { name: "Create a new collection" }));
  fireEvent.keyDown(document.activeElement!, { key: "Tab" }); expect(document.activeElement).toBe(ui.getByRole("button", { name: "Close" }));
  fireEvent.keyDown(dialog, { key: "Escape" }); expect(screen.queryByRole("dialog")).toBeNull();
  expect(document.activeElement).toBe(trigger); expect(save).not.toHaveBeenCalled();
});

it("disables duplicate submissions for the same translation while saving", async () => {
  const client = translationCardsClient(); const normal = client.saveMeaning; let release!: () => void;
  const save = vi.spyOn(client, "saveMeaning").mockImplementation(async body => { await new Promise<void>(r => { release = r; }); return normal(body); });
  await mount(client); selectDetails(); const button = await green();
  fireEvent.click(button); fireEvent.click(button); expect(save).toHaveBeenCalledTimes(1); expect((button as HTMLButtonElement).disabled).toBe(true);
  await act(async () => { release(); }); await green("Remove from Leitner");
  expect(await client.getCollectionItems("leitner")).toHaveLength(1);
});

it("never treats failed membership reads as absence and recovers on explicit reload", async () => {
  const client = translationCardsClient(); const travel = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0", collectionId: travel.id });
  const original = client.getCollectionItems; const read = vi.spyOn(client, "getCollectionItems").mockImplementation(id =>
    id === travel.id ? Promise.reject(new Error("Unavailable")) : original(id));
  const save = vi.spyOn(client, "saveMeaning"); await mount(client); selectDetails(); const ui = pick();
  await ui.findByRole("alert"); const input = ui.getByRole("checkbox", { name: "Travel" }) as HTMLInputElement;
  expect(input.disabled).toBe(true); fireEvent.click(input); expect(save).not.toHaveBeenCalled();
  read.mockImplementation(original); fireEvent.click(ui.getByRole("button", { name: "Try again" }));
  expect((await checkbox(ui, "Travel")).checked).toBe(true);
});

it("refreshes membership when the popup is reopened after an external collection change", async () => {
  const client = translationCardsClient(); const travel = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  await mount(client); selectDetails(); let ui = pick(); expect((await checkbox(ui, "Travel")).checked).toBe(false);
  fireEvent.click(ui.getByRole("button", { name: "Close" }));
  await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0", collectionId: travel.id });
  ui = pick(); expect((await checkbox(ui, "Travel")).checked).toBe(true);
});

it("ignores delayed membership from the previously selected translation", async () => {
  const client = translationCardsClient();
  await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0" });
  const original = client.getCollectionItems; let release!: () => void; let reads = 0;
  client.getCollectionItems = async id => { const items = await original(id); reads++;
    if (reads === 2) await new Promise<void>(r => { release = r; }); return items; };
  await mount(client); selectDetails(); await waitFor(() => expect(release).toBeTypeOf("function"));
  selectDetails("to walk"); expect((await green()).getAttribute("aria-pressed")).toBe("false");
  await act(async () => { release(); }); expect((await green()).getAttribute("aria-pressed")).toBe("false");
});


it("keeps an absent membership unchecked when adding fails and retries without losing the destination", async () => {
  const client = translationCardsClient(); const travel = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  const normal = client.saveMeaning; const save = vi.spyOn(client, "saveMeaning").mockRejectedValueOnce(new Error("Offline")).mockImplementation(normal);
  await mount(client); selectDetails(); const ui = pick(); const input = await checkbox(ui, "Travel");
  fireEvent.click(input); await ui.findByRole("alert"); await checkbox(ui, "Travel"); expect(input.checked).toBe(false);
  expect(await client.getVocabulary(pair.id)).toHaveLength(0); fireEvent.click(input);
  await waitFor(() => expect(input.checked).toBe(true)); expect(save).toHaveBeenCalledTimes(2);
  expect(save).toHaveBeenLastCalledWith({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0", collectionId: travel.id });
});

it("waits for confirmed Leitner membership before enabling the toggle or showing its pressed state", async () => {
  const client = translationCardsClient(); await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "card-translation-1-0" });
  const original = client.getCollectionItems; let release!: () => void; let reads = 0;
  client.getCollectionItems = async id => { const items = await original(id); reads++;
    if (reads === 2) await new Promise<void>(r => { release = r; }); return items; };
  await mount(client); selectDetails(); await waitFor(() => expect(release).toBeTypeOf("function"));
  const button = screen.getByRole("button", { name: "Save to Leitner" }) as HTMLButtonElement;
  expect(button.disabled).toBe(true); expect(button.getAttribute("aria-pressed")).toBeNull();
  await act(async () => { release(); }); expect((await green("Remove from Leitner")).getAttribute("aria-pressed")).toBe("true");
});


it("does not claim a save when the API returns success without committing collection membership", async () => {
  const client = translationCardsClient();
  const normal = client.saveMeaning;
  vi.spyOn(client, "saveMeaning").mockImplementation(async body => {
    const saved = await normal(body);
    await client.removeCollectionItem("leitner", saved.id);
    return saved;
  });
  await mount(client); selectDetails(); fireEvent.click(await green());
  await screen.findByRole("alert");
  expect(screen.queryByText("Saved to Leitner")).toBeNull();
  expect((await green()).getAttribute("aria-pressed")).toBe("false");
  expect(await client.getCollectionItems("leitner")).toHaveLength(0);
});
