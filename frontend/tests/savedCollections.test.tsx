import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, expect, it, vi } from "vitest";
import App from "../src/App";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { i18n } from "../src/i18n";
import type { ApiClient } from "../src/api/client";
import { fixtureClient, pair, user } from "./workspaceFixtures";

beforeEach(async () => { await i18n.changeLanguage("en"); });
async function fixture() {
  const client = fixtureClient();
  const first = await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "translation-a" });
  const second = await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "translation-b" });
  const read = client.getCollectionItems;
  client.getCollectionItems = async id => (await read(id)).map(item => item.userMeaningId === second.id
    ? { ...item, translationText: "walk" } : item);
  const travel = await client.createCollection({ languagePairId: pair.id, name: "Travel" });
  const work = await client.createCollection({ languagePairId: pair.id, name: "Work" });
  const empty = await client.createCollection({ languagePairId: pair.id, name: "Empty" });
  await client.addCollectionItem(travel.id, first.id); await client.addCollectionItem(work.id, second.id);
  return { client, first, second, travel, work, empty };
}
const navigation = () => within(screen.getByRole("navigation", { name: "LexiLoop features" }));
async function open(client: ApiClient, count = 2) {
  render(<ThemeProvider><App user={user} onSignOut={() => {}} client={client} /></ThemeProvider>);
  await screen.findByText("Loaded vocabulary"); fireEvent.click(navigation().getByRole("button", { name: "Leitner" }));
  await screen.findByText(count === 1 ? "1 item" : count + " items");
}
function select(id: string) { fireEvent.change(screen.getByLabelText("Collections"), { target: { value: id } }); }

it("exposes only real collections, defaults to Leitner and hides custom-only vocabulary there", async () => {
  const client = fixtureClient(); const custom = await client.createCollection({ languagePairId: pair.id, name: "Custom" });
  await client.saveMeaning({ languagePairId: pair.id, senseTranslationId: "translation-a", collectionId: custom.id });
  await open(client, 0); expect((screen.getByLabelText("Collections") as HTMLSelectElement).value).toBe("leitner");
  expect(screen.queryByRole("option", { name: "Saved Vocabulary" })).toBeNull();
  expect([...screen.getByLabelText("Collections").querySelectorAll("option")].every(o => o.value !== "")).toBe(true);
  expect(screen.queryByText("to go", { selector: "span > bdi" })).toBeNull();
  select(custom.id); await screen.findByText("1 item"); expect(screen.getByText("to go", { selector: "span > bdi" })).toBeTruthy();
});

it("uses committed membership rows even if the internal vocabulary read is stale", async () => {
  const { client } = await fixture(); client.getVocabulary = async () => [];
  await open(client); expect(screen.getByText("to go", { selector: "span > bdi" })).toBeTruthy();
  expect(screen.getByText("walk", { selector: "span > bdi" })).toBeTruthy();
});

it("keeps loaded items when choosing the already selected collection", async () => {
  const { client } = await fixture(); await open(client); select("leitner");
  expect(screen.getByText("to go", { selector: "span > bdi" })).toBeTruthy();
  fireEvent.click(navigation().getByRole("button", { name: "Collections" }));
  fireEvent.click(screen.getByRole("button", { name: "Leitner system", pressed: true }));
  expect(screen.getAllByRole("button", { name: "Remove from Collection" })).toHaveLength(2);
});

it("scopes counts, rows and text filters to each collection", async () => {
  const { client, travel, work } = await fixture(); await open(client); select(travel.id); await screen.findByText("1 item");
  expect(screen.queryByText("walk", { selector: "span > bdi" })).toBeNull();
  fireEvent.change(screen.getByLabelText("Filter collection words"), { target: { value: "walk" } });
  expect(screen.getByText("No matching saved meanings.")).toBeTruthy(); select(work.id);
  await screen.findByText("walk", { selector: "span > bdi" }); expect(await client.getVocabulary(pair.id)).toHaveLength(2);
});

it("shows empty collections without falling back to an aggregate list", async () => {
  const { client, empty } = await fixture(); await open(client); select(empty.id); await screen.findByText("0 items");
  expect(screen.getByText("No items here yet.")).toBeTruthy(); expect(screen.queryByText("walk", { selector: "span > bdi" })).toBeNull();
});

it("removes only the selected membership and preserves other collections and personal identity", async () => {
  const { client, travel, first } = await fixture(); const remove = vi.spyOn(client, "removeUserMeaning");
  await open(client); select(travel.id); await screen.findByText("1 item"); fireEvent.click(screen.getByRole("button", { name: "Remove" }));
  fireEvent.click(screen.getByRole("button", { name: "Confirm removal" })); await screen.findByText("0 items");
  expect(await client.getCollectionItems(travel.id)).toHaveLength(0);
  expect((await client.getCollectionItems("leitner")).some(item => item.userMeaningId === first.id)).toBe(true);
  expect(await client.getVocabulary(pair.id)).toHaveLength(2); expect(remove).not.toHaveBeenCalled();
});

it("ignores a delayed response after changing the selected collection", async () => {
  const { client, travel, work } = await fixture(); let release!: () => void; const original = client.getCollectionItems;
  client.getCollectionItems = async id => { if (id === travel.id) await new Promise<void>(r => { release = r; }); return original(id); };
  await open(client); select(travel.id); await screen.findByText("Loading...");
  expect(screen.queryByText("to go", { selector: "span > bdi" })).toBeNull(); select(work.id);
  await screen.findByText("walk", { selector: "span > bdi" }); await act(async () => { release(); });
  expect(screen.queryByText("to go", { selector: "span > bdi" })).toBeNull();
});

it("shows membership errors instead of all vocabulary and recovers on retry", async () => {
  const { client, travel } = await fixture(); const original = client.getCollectionItems;
  const read = vi.spyOn(client, "getCollectionItems").mockImplementation(id => id === travel.id ? Promise.reject(new Error("Membership unavailable")) : original(id));
  await open(client); select(travel.id); await screen.findByText("Membership unavailable");
  expect(screen.queryByText("to go", { selector: "span > bdi" })).toBeNull(); read.mockImplementation(original);
  fireEvent.click(screen.getByRole("button", { name: "Try again" })); await screen.findByText("to go", { selector: "span > bdi" });
});

it("does not offer an aggregate add-from-saved pool in collection management", async () => {
  const { client } = await fixture(); await open(client); fireEvent.click(navigation().getByRole("button", { name: "Collections" }));
  expect(screen.queryByText("Add from saved vocabulary")).toBeNull(); expect(screen.queryByRole("button", { name: "Add" })).toBeNull();
});
