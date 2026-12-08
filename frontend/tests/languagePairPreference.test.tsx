import { act, fireEvent, render, screen } from "@testing-library/react";
import { StrictMode } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import App from "../src/App";
import type { ApiClient } from "../src/api/client";
import type { SessionUser } from "../src/api/types";
import { i18n } from "../src/i18n";
import { ThemeProvider } from "../src/theme/ThemeProvider";
import { fixtureClient, otherPair, pair, user } from "./workspaceFixtures";

async function mount(client: ApiClient, account: SessionUser = user) {
  const onSignOut = vi.fn();
  const view = render(<StrictMode><ThemeProvider>
    <App user={account} onSignOut={onSignOut} client={client} />
  </ThemeProvider></StrictMode>);
  await screen.findByText("Loaded vocabulary");
  return { ...view, onSignOut };
}
function choose(learning: string, reference: string) {
  fireEvent.click(screen.getByRole("button", { name: /Learning:.*Reference:/ }));
  fireEvent.change(screen.getByLabelText("Learning language"), { target: { value: learning } });
  fireEvent.change(screen.getByLabelText("Reference language"), { target: { value: reference } });
  fireEvent.click(screen.getByRole("button", { name: "Apply" }));
}
beforeEach(async () => { await i18n.changeLanguage("en"); });

describe("server-owned learning and reference preference", () => {
  it("restores the server preference with empty browser storage without first loading the default workspace", async () => {
    const client = fixtureClient(); const vocabulary = vi.spyOn(client, "getVocabulary");
    const save = vi.spyOn(client, "setPreferredLanguagePair");
    const first = await mount(client); choose("de", "fr");
    await screen.findByRole("button", { name: /Learning: German.*Reference: French/ });
    expect(save).toHaveBeenCalledWith(otherPair.id);
    first.unmount(); localStorage.clear(); vocabulary.mockClear();

    await mount({ ...client });
    expect(screen.getByRole("button", { name: /Learning: German.*Reference: French/ })).toBeTruthy();
    expect(vocabulary).toHaveBeenCalled();
    expect(vocabulary.mock.calls.every(([id]) => id === otherPair.id)).toBe(true);
    fireEvent.click(screen.getByRole("button", { name: /Learning: German.*Reference: French/ }));
    expect((screen.getByLabelText("Learning language") as HTMLSelectElement).value).toBe("de");
    expect((screen.getByLabelText("Reference language") as HTMLSelectElement).value).toBe("fr");
  });

  it("restores both language roles after creating a pair, signing out and signing in on a fresh browser", async () => {
    const client = fixtureClient(); const create = vi.spyOn(client, "createLanguagePair");
    const first = await mount(client); choose("fr", "de");
    await screen.findByRole("button", { name: /Learning: French.*Reference: German/ });
    fireEvent.click(screen.getByRole("button", { name: "Sign out" }));
    expect(first.onSignOut).toHaveBeenCalledOnce(); first.unmount(); localStorage.clear();

    await mount({ ...client });
    expect(screen.getByRole("button", { name: /Learning: French.*Reference: German/ })).toBeTruthy();
    expect(create).toHaveBeenCalledOnce();
  });

  it("uses each account's server preference independently", async () => {
    const clientA = fixtureClient(); const clientB = fixtureClient();
    const first = await mount(clientA); choose("de", "fr");
    await screen.findByRole("button", { name: /Learning: German.*Reference: French/ }); first.unmount();
    const second = await mount(clientB, { ...user, id: "local-user-b" });
    expect(screen.getByRole("button", { name: /Learning: German.*Reference: English/ })).toBeTruthy();
    choose("fr", "de"); await screen.findByRole("button", { name: /Learning: French.*Reference: German/ });
    second.unmount(); localStorage.clear();
    await mount(clientA);
    expect(screen.getByRole("button", { name: /Learning: German.*Reference: French/ })).toBeTruthy();
  });

  it("does not save drafts or Cancel", async () => {
    const client = fixtureClient(); const save = vi.spyOn(client, "setPreferredLanguagePair");
    const first = await mount(client); choose("de", "fr");
    await screen.findByRole("button", { name: /Learning: German.*Reference: French/ });
    fireEvent.click(screen.getByRole("button", { name: /Learning: German.*Reference: French/ }));
    fireEvent.change(screen.getByLabelText("Learning language"), { target: { value: "en" } });
    fireEvent.click(screen.getByRole("button", { name: "Cancel" })); first.unmount(); localStorage.clear();
    await mount(client);
    expect(screen.getByRole("button", { name: /Learning: German.*Reference: French/ })).toBeTruthy();
    expect(save).toHaveBeenCalledOnce();
  });

  it("keeps the previous preference if creation fails", async () => {
    const client = fixtureClient(); client.createLanguagePair = vi.fn().mockRejectedValue(new Error("Could not create pair"));
    const first = await mount(client); choose("de", "fr");
    await screen.findByRole("button", { name: /Learning: German.*Reference: French/ });
    choose("fr", "de"); await screen.findByText("Could not create pair"); first.unmount(); localStorage.clear();
    await mount(client);
    expect(screen.getByRole("button", { name: /Learning: German.*Reference: French/ })).toBeTruthy();
  });

  it("waits for persistence and prevents duplicate Apply requests", async () => {
    const client = fixtureClient(); let complete!: () => void;
    const pending = new Promise<void>(resolve => { complete = resolve; });
    const normal = client.setPreferredLanguagePair;
    client.setPreferredLanguagePair = vi.fn(async id => { await pending; return normal(id); });
    await mount(client); choose("de", "fr");
    fireEvent.click(screen.getByRole("button", { name: "Apply" }));
    expect(screen.getByRole("button", { name: /Learning: German.*Reference: English/ })).toBeTruthy();
    expect(client.setPreferredLanguagePair).toHaveBeenCalledOnce();
    await act(async () => { complete(); });
    await screen.findByRole("button", { name: /Learning: German.*Reference: French/ });
  });

  it("keeps the active pair and allows retry if saving an existing pair fails", async () => {
    const client = fixtureClient(); const normal = client.setPreferredLanguagePair;
    client.setPreferredLanguagePair = vi.fn().mockRejectedValueOnce(new Error("Could not save preference")).mockImplementation(normal);
    await mount(client); choose("de", "fr"); await screen.findByText("Could not save preference");
    expect(screen.getByRole("button", { name: /Learning: German.*Reference: English/ })).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Apply" }));
    await screen.findByRole("button", { name: /Learning: German.*Reference: French/ });
  });

  it("ignores an old browser-only preference and falls back when the server has no preferred pair", async () => {
    localStorage.setItem("lexiloop.languagePairs.selected:" + user.id, otherPair.id);
    const client = fixtureClient(); client.getLanguagePairs = async () => [pair];
    const save = vi.spyOn(client, "setPreferredLanguagePair");
    await mount(client);
    expect(screen.getByRole("button", { name: /Learning: German.*Reference: English/ })).toBeTruthy();
    expect(save).not.toHaveBeenCalled();
  });
});
