import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { useCollections } from "./hooks/useCollections";
import type { UserMeaningDto } from "../../api/types";
import { EmptyState } from "../../components/ui/EmptyState";
import { StatusMessage } from "../../components/ui/StatusMessage";

type Props = { model: ReturnType<typeof useCollections>; vocabulary: UserMeaningDto[]; vocabularyReady: boolean };
export function CollectionsTab({ model: m, vocabulary, vocabularyReady }: Props) {
  const { t } = useTranslation();
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [filter, setFilter] = useState("");
  const selected = m.selectedCollection;
  const members = new Set(m.collectionItems.map(item => item.userMeaningId));
  const visible = vocabulary.filter(item => (item.wordText + " " + item.translationText)
    .toLocaleLowerCase().includes(filter.trim().toLocaleLowerCase()));
  return (
    <section className="tab-panel collections-view">
      <div className="panel">
        <div className="panel-title"><h2>{t("collections.title")}</h2><span>{t("collections.count", { count: m.collections.length })}</span></div>
        <form className="stack-form" onSubmit={m.createCollection}>
          <label>{t("collections.fields.name")}<input value={m.newCollectionName} required
            onChange={event => m.setNewCollectionName(event.target.value)} /></label>
          <label>{t("collections.fields.tags")}<input value={m.newCollectionTags}
            onChange={event => m.setNewCollectionTags(event.target.value)} /></label>
          <button type="submit" disabled={m.busy || m.status === "loading" || !m.newCollectionName.trim()}>{t("collections.actions.create")}</button>
        </form>
        <div className="list" aria-label={t("collections.title")}>
          {m.collections.map(collection => <button key={collection.id} className={collection.id === selected?.id ? "list-row selected" : "list-row"}
            aria-pressed={collection.id === selected?.id} disabled={m.busy}
            onClick={() => { m.selectCollection(collection.id); setConfirmDelete(false); }}>
            <span><bdi>{collection.name}</bdi></span>
            {collection.isSystem && <small>{t("common.states.system")}</small>}
          </button>)}
        </div>
      </div>
      <div className="panel">
        <h2><bdi>{selected?.name ?? t("collections.states.noSelection")}</bdi></h2>
        {selected?.tags.length ? <p>{selected.tags.map(tag => <bdi className="tag" key={tag}>{tag}</bdi>)}</p> : null}
        {selected && !selected.isSystem && <>
          <form className="inline-form rename-form" onSubmit={m.renameCollection}>
            <label>{t("collections.forms.rename")}<input value={m.renameCollectionName} required
              onChange={event => m.setRenameCollectionName(event.target.value)} /></label>
            <button type="submit" disabled={m.busy || !m.renameCollectionName.trim()
              || m.renameCollectionName.trim() === selected.name}>{t("common.buttons.rename")}</button>
          </form>
          {confirmDelete ? <div className="confirm-actions" role="group" aria-label={t("workspace.confirmDeleteCollection")}>
            <p>{t("workspace.deleteCollectionWarning")}</p>
            <button className="danger" disabled={m.busy} onClick={async () => {
              if (await m.deleteCollection()) setConfirmDelete(false);
            }}>{t("workspace.confirmDelete")}</button>
            <button className="secondary-button" disabled={m.busy} onClick={() => setConfirmDelete(false)}>{t("common.buttons.cancel")}</button>
          </div> : <button className="danger" disabled={m.busy}
            onClick={() => setConfirmDelete(true)}>{t("collections.actions.deleteSelected")}</button>}
        </>}
        {selected?.isSystem && <p>{t("workspace.systemCollection")}</p>}
        <h3>{t("collections.sections.items")} ({m.collectionItems.length})</h3>
        <StatusMessage status={m.itemsStatus} message={m.itemsStatus === "loading" ? t("workspace.loading") : m.itemsMessage} compact />
        {m.itemsStatus === "error" && <button onClick={() => void m.refreshCollectionItems()}>{t("auth.retry")}</button>}
        <div className="table-list">
          {m.collectionItems.map(item => <div className="data-row" key={item.id}>
            <div><strong><bdi>{item.wordText}</bdi></strong><span><bdi>{item.translationText}</bdi></span></div>
            <button className="secondary-button" disabled={m.busy} onClick={() => void m.removeItemFromCollection(item.userMeaningId)}>
              {t("collections.actions.removeFromCollection")}</button>
          </div>)}
          {m.itemsStatus === "ready" && m.collectionItems.length === 0 && <EmptyState
            title={t("collections.empty.itemsTitle")} description={t("collections.empty.itemsDescription")} />}
        </div>
        <h3>{t("collections.sections.addSaved")}</h3>
        <label>{t("workspace.filterSaved")}<input value={filter} onChange={event => setFilter(event.target.value)} /></label>
        <div className="table-list compact">
          {visible.map(item => <div className="data-row" key={item.id}>
            <div><strong><bdi>{item.wordText}</bdi></strong><span><bdi>{item.translationText}</bdi></span></div>
            <button disabled={m.busy || !vocabularyReady || !selected || m.itemsStatus !== "ready" || members.has(item.id)}
              onClick={() => void m.addItemToCollection(item.id)}>{t(members.has(item.id) ? "workspace.alreadyAdded" : "common.buttons.add")}</button>
          </div>)}
          {visible.length === 0 && <p>{t(vocabulary.length ? "workspace.noFilterMatches" : "collections.empty.savedDescription")}</p>}
        </div>
      </div>
    </section>
  );
}
