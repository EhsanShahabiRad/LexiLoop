import { useEffect, useId, useRef, useState, type ReactNode } from "react";
import { createPortal } from "react-dom";
import { useTranslation } from "react-i18next";
import type { SenseTranslationDto } from "../../api/types";
import type { DictionaryLearningActions } from "./DictionaryPresentationTypes";
import { useMeaningCollectionMembership } from "./hooks/useMeaningCollectionMembership";

export function DictionaryCardSaveActions({ translation, actions }: {
  translation: SenseTranslationDto; actions: DictionaryLearningActions;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [creating, setCreating] = useState(false);
  const [name, setName] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<"update" | "create" | null>(null);
  const [message, setMessage] = useState("");
  const pending = useRef(false);
  const saving = busy || actions.savingIds.includes(translation.id);
  const leitner = actions.collections.find(c => c.isSystem && (c.kind === 2 || c.kind === "Leitner" || c.kind === "leitner"));
  const choices = actions.collections.filter(c => c.id !== leitner?.id);
  const membership = useMeaningCollectionMembership(translation.id, actions.readCollectionItems);
  const { entries, load } = membership;
  const choicesKey = choices.map(c => c.id).join(",");
  const leitnerState = leitner ? entries[leitner.id] : undefined;
  const inLeitner = leitnerState?.status === "ready" && !!leitnerState.item;
  useEffect(() => { if (leitner) void load(leitner.id); }, [leitner?.id, load]);
  useEffect(() => { if (open) choices.forEach(c => { void load(c.id); }); }, [open, choicesKey, load]);

  async function toggle(collectionId: string, collectionName: string) {
    const current = entries[collectionId];
    if (pending.current || current?.status !== "ready") return;
    pending.current = true; setBusy(true); setError(null); setMessage("");
    try {
      const success = current.item
        ? await actions.removeFromCollection(collectionId, current.item.userMeaningId)
        : await actions.save(translation, collectionId === leitner?.id ? undefined : collectionId);
      if (!success) { setError("update"); await load(collectionId); return; }
      if (current.item) membership.removed(collectionId);
      else {
        const confirmed = await load(collectionId);
        if (confirmed !== "present") { if (confirmed === "absent") setError("update"); return; }
      }
      setMessage(t(current.item ? "dictionary.save.removedFrom" : "dictionary.save.savedIn", { name: collectionName }));
    } catch { setError("update"); await load(collectionId); }
    finally { pending.current = false; setBusy(false); }
  }
  async function create() {
    if (pending.current || !name.trim()) return;
    pending.current = true; setBusy(true); setError(null);
    try {
      if (await actions.createCollection(name.trim())) { setName(""); setCreating(false); }
      else setError("create");
    } catch { setError("create"); }
    finally { pending.current = false; setBusy(false); }
  }
  function readError(collectionId: string) {
    return <div className="collection-membership-error" role="alert">
      <p>{t("dictionary.save.membershipFailed")}</p>
      <button type="button" className="secondary-button" disabled={saving || actions.collectionsBusy}
        onClick={() => void load(collectionId)}>{t("auth.retry")}</button>
    </div>;
  }
  return <div className="dictionary-card-actions">
    <div className="dictionary-card-buttons">
      <button type="button" className="card-save-button collection" disabled={!actions.canSave || saving}
        title={t("dictionary.save.choose")} aria-label={t("dictionary.save.choose")}
        onClick={() => { setError(null); setCreating(false); setOpen(true); }}>
        <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
          <path d="M3 5h10M3 10h10M3 15h6M18 10v10M13 15h10" />
        </svg>
      </button>
      <button type="button" className="card-save-button leitner"
        disabled={!actions.canSave || saving || actions.collectionsBusy || leitnerState?.status !== "ready"}
        title={t(inLeitner ? "dictionary.save.removeLeitner" : "dictionary.save.leitner")}
        aria-label={t(inLeitner ? "dictionary.save.removeLeitner" : "dictionary.save.leitner")}
        aria-pressed={leitnerState?.status === "ready" ? inLeitner : undefined}
        onClick={() => { if (leitner) void toggle(leitner.id, leitner.name); }}>
        <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" strokeWidth="2" aria-hidden="true">
          <path d="M6 4V2h12v2M4 6V4h16v2" /><rect x="3" y="7" width="18" height="15" rx="2" />
          {inLeitner && <path d="m7 14 3 3 7-7" />}
        </svg>
      </button>
    </div>
    {message && <small className="card-save-feedback" role="status">{message}</small>}
    {!open && error && <small className="card-save-feedback" role="alert">{t("dictionary.save.failed")}</small>}
    {leitner && leitnerState?.status === "error" && readError(leitner.id)}
    {leitner && (!leitnerState || leitnerState.status === "loading") && <small role="status">{t("dictionary.save.loadingMembership")}</small>}
    {!leitner && actions.collectionsStatus === "ready" && <div role="alert">
      <p>{t("dictionary.save.leitnerUnavailable")}</p>
      <button type="button" onClick={() => void actions.reloadCollections()}>{t("auth.retry")}</button>
    </div>}
    {open && <CollectionDialog title={t("dictionary.save.choose")}
      busy={saving || actions.collectionsBusy} close={() => setOpen(false)}>
      {actions.collectionsStatus === "loading" && !actions.collectionsBusy && <p role="status">{t("workspace.loadingCollections")}</p>}
      {actions.collectionsStatus === "error" && !error && <div role="alert">
        <p>{actions.collectionMessage}</p>
        <button type="button" onClick={() => void actions.reloadCollections()}>{t("auth.retry")}</button>
      </div>}
      {error && <p role="alert">{t(error === "update" ? "dictionary.save.failed" : "dictionary.save.createFailed")}</p>}
      <div className="collection-picker-list">{choices.map(collection => {
        const state = entries[collection.id];
        return <div key={collection.id}>
          <label className="collection-picker-row"><bdi>{collection.name}</bdi>
            <input type="checkbox" checked={!!state?.item} aria-busy={!state || state.status === "loading"}
              disabled={!actions.canSave || saving || actions.collectionsBusy || actions.collectionsStatus === "loading" || state?.status !== "ready"}
              onChange={() => void toggle(collection.id, collection.name)} />
          </label>
          {(!state || state.status === "loading") && <small role="status">{t("dictionary.save.loadingMembership")}</small>}
          {state?.status === "error" && readError(collection.id)}
        </div>;
      })}</div>
      {!choices.length && actions.collectionsStatus === "ready" && <p>{t("dictionary.save.noCollections")}</p>}
      {creating ? <form className="stack-form" onSubmit={event => { event.preventDefault(); void create(); }}>
        <label>{t("collections.fields.name")}<input autoFocus value={name} maxLength={120} required
          disabled={saving || actions.collectionsBusy || actions.collectionsStatus === "loading"} onChange={event => setName(event.target.value)} /></label>
        <button type="submit" disabled={saving || actions.collectionsBusy || actions.collectionsStatus === "loading" || !name.trim()}>{t("collections.actions.create")}</button>
      </form> : <button type="button" className="secondary-button" disabled={saving || actions.collectionsBusy || actions.collectionsStatus === "loading"}
        onClick={() => { setError(null); setCreating(true); }}>{t("dictionary.save.newCollection")}</button>}
    </CollectionDialog>}
  </div>;
}

function CollectionDialog({ title, busy, close, children }: {
  title: string; busy: boolean; close: () => void; children: ReactNode;
}) {
  const { t } = useTranslation(); const id = useId(); const dialog = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const previous = document.activeElement as HTMLElement | null;
    const overflow = document.body.style.overflow;
    document.body.style.overflow = "hidden";
    dialog.current?.focus();
    return () => { document.body.style.overflow = overflow; if (previous?.isConnected) previous.focus(); };
  }, []);
  return createPortal(<div className="collection-picker-backdrop" onClick={event => {
    if (event.target === event.currentTarget && !busy) close();
  }}>
    <div className="collection-picker-dialog" role="dialog" aria-modal="true" aria-labelledby={id} tabIndex={-1} ref={dialog}
      onKeyDown={event => {
        if (event.key === "Escape" && !busy) { event.stopPropagation(); close(); }
        if (event.key !== "Tab") return;
        const nodes = [...(dialog.current?.querySelectorAll<HTMLElement>("button:not(:disabled), input:not(:disabled)") ?? [])];
        const first = nodes[0], last = nodes.at(-1);
        if (!first) { event.preventDefault(); return; }
        if (event.shiftKey && (document.activeElement === first || document.activeElement === dialog.current)) {
          event.preventDefault(); last?.focus();
        } else if (!event.shiftKey && (document.activeElement === last || document.activeElement === dialog.current)) {
          event.preventDefault(); first.focus();
        }
      }}>
      <div className="panel-title"><h3 id={id}>{title}</h3>
        <button type="button" className="secondary-button" disabled={busy} onClick={close}>{t("dictionary.save.close")}</button></div>
      {children}
    </div>
  </div>, document.body);
}
