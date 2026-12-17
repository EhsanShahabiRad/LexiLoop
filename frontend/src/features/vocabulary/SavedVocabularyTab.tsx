import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { CollectionDto, CollectionItemDto, UserMeaningDto } from "../../api/types";
import { EmptyState } from "../../components/ui/EmptyState";
import { StatusMessage } from "../../components/ui/StatusMessage";
import type { LoadState } from "../../shared/appTypes";

type Props = {
  vocabulary: UserMeaningDto[];
  collections: CollectionDto[];
  selectedCollectionId: string;
  collectionItems: CollectionItemDto[];
  collectionItemsStatus: LoadState;
  busy: boolean;
  onSelectCollection: (id: string) => void;
  onRemoveFromCollection: (id: string) => Promise<boolean>;
};

export function SavedVocabularyTab(props: Props) {
  const { t } = useTranslation();
  const [filter, setFilter] = useState("");
  const [sort, setSort] = useState("newest");
  const [confirmId, setConfirmId] = useState("");
  const collectionReady = !!props.selectedCollectionId && props.collectionItemsStatus === "ready";
  const selected = props.collections.find(item => item.id === props.selectedCollectionId);
  const scopedVocabulary = collectionReady
    ? props.collectionItems.filter(item => item.collectionId === props.selectedCollectionId) : [];
  const metadata = new Map(props.vocabulary.map(item => [item.id, item]));
  const search = filter.trim().normalize("NFC").toLocaleLowerCase();
  const visible = scopedVocabulary.filter(item =>
    [item.wordText, item.translationText, metadata.get(item.userMeaningId)?.partOfSpeechName ?? ""].some(text =>
      text.normalize("NFC").toLocaleLowerCase().includes(search)))
    .sort((a, b) => sort === "alphabetical" ? a.wordText.localeCompare(b.wordText) : b.addedAtUtc.localeCompare(a.addedAtUtc));
  return (
    <section className="tab-panel saved-view">
      <div className="panel primary-panel">
        <div className="panel-title"><h2>{selected?.name ?? t("collections.title")}</h2>
          {collectionReady && <span>{t("listView.count", { count: scopedVocabulary.length })}</span>}</div>
        <div className="workspace-toolbar">
          <label>{t("listView.filter")}<input value={filter} onChange={event => setFilter(event.target.value)} /></label>
          <label>{t("workspace.sort")}<select value={sort} onChange={event => setSort(event.target.value)}>
            <option value="newest">{t("workspace.newest")}</option><option value="alphabetical">{t("workspace.alphabetical")}</option>
          </select></label>
          <label>{t("collections.title")}<select value={props.selectedCollectionId}
            onChange={event => { setConfirmId(""); props.onSelectCollection(event.target.value); }} disabled={props.busy || !props.selectedCollectionId}>
            {props.collections.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
          </select></label>
        </div>
        {props.selectedCollectionId && props.collectionItemsStatus === "loading" &&
          <StatusMessage status="loading" message={t("workspace.loading")} compact />}
        {!props.selectedCollectionId && <EmptyState title={t("collections.states.noSelection")} description={t("listView.noCollection")} />}
        <div className="table-list" aria-busy={!collectionReady && props.collectionItemsStatus === "loading"}>
          {visible.map(item => <div className="data-row" key={item.id}>
            <div><strong><bdi>{item.wordText}</bdi></strong><span><bdi>{item.translationText}</bdi></span>
              {metadata.get(item.userMeaningId)?.partOfSpeechName && <small>{metadata.get(item.userMeaningId)?.partOfSpeechName}</small>}
            </div>
            <div className="row-actions">
              {confirmId === item.id ? <div className="confirm-actions" role="group" aria-label={t("listView.confirmRemove")}>
                <span>{t("listView.removeWarning")}</span>
                <button className="danger" disabled={props.busy} onClick={async () => {
                  if (await props.onRemoveFromCollection(item.userMeaningId)) setConfirmId("");
                }}>{t("workspace.confirmRemove")}</button>
                <button className="secondary-button" disabled={props.busy}
                  onClick={() => setConfirmId("")}>{t("common.buttons.cancel")}</button>
              </div> : <button className="danger" disabled={props.busy}
                onClick={() => setConfirmId(item.id)}>{t("common.buttons.remove")}</button>}
            </div>
          </div>)}
          {visible.length === 0 && collectionReady && <EmptyState
            title={t(!scopedVocabulary.length ? "collections.empty.itemsTitle" : "workspace.noFilterMatches")}
            description={t(!scopedVocabulary.length ? "listView.emptyDescription" : "workspace.changeFilter")} />}
        </div>
      </div>
    </section>
  );
}
