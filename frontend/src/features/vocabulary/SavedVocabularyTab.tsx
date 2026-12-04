import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { CollectionDto, CollectionItemDto, UserMeaningDto } from "../../api/types";
import { EmptyState } from "../../components/ui/EmptyState";

type Props = {
  vocabulary: UserMeaningDto[];
  collections: CollectionDto[];
  selectedCollectionId: string;
  collectionItems: CollectionItemDto[];
  busy: boolean;
  pendingIds: string[];
  canUseCollections: boolean;
  onSelectCollection: (id: string) => void;
  onAddToCollection: (id: string) => unknown;
  onRemoveSavedMeaning: (id: string) => Promise<boolean>;
};

export function SavedVocabularyTab(props: Props) {
  const { t } = useTranslation();
  const [filter, setFilter] = useState("");
  const [sort, setSort] = useState("newest");
  const [confirmId, setConfirmId] = useState("");
  const search = filter.trim().normalize("NFC").toLocaleLowerCase();
  const visible = props.vocabulary.filter(item =>
    [item.wordText, item.translationText, item.partOfSpeechName ?? ""].some(text =>
      text.normalize("NFC").toLocaleLowerCase().includes(search)))
    .sort((a, b) => sort === "alphabetical" ? a.wordText.localeCompare(b.wordText) : b.addedAtUtc.localeCompare(a.addedAtUtc));
  return (
    <section className="tab-panel saved-view">
      <div className="panel primary-panel">
        <div className="panel-title"><h2>{t("saved.title")}</h2><span>{t("saved.count", { count: props.vocabulary.length })}</span></div>
        <div className="workspace-toolbar">
          <label>{t("workspace.filterSaved")}<input value={filter} onChange={event => setFilter(event.target.value)} /></label>
          <label>{t("workspace.sort")}<select value={sort} onChange={event => setSort(event.target.value)}>
            <option value="newest">{t("workspace.newest")}</option><option value="alphabetical">{t("workspace.alphabetical")}</option>
          </select></label>
          <label>{t("workspace.addTo")}<select value={props.selectedCollectionId}
            onChange={event => props.onSelectCollection(event.target.value)} disabled={props.busy}>
            <option value="">{t("collections.placeholders.selectCollection")}</option>
            {props.collections.map(item => <option key={item.id} value={item.id}>{item.name}</option>)}
          </select></label>
        </div>
        <div className="table-list">
          {visible.map(item => <div className="data-row" key={item.id}>
            <div><strong><bdi>{item.wordText}</bdi></strong><span><bdi>{item.translationText}</bdi></span>
              <small>{item.partOfSpeechName ?? item.partOfSpeechCode} · {item.sourceLanguageCode} &rarr; {item.targetLanguageCode}</small>
            </div>
            <div className="row-actions">
              <button disabled={props.busy || !props.canUseCollections || !props.selectedCollectionId
                || props.collectionItems.some(member => member.userMeaningId === item.id)}
                onClick={() => void props.onAddToCollection(item.id)}>
                {t(props.collectionItems.some(member => member.userMeaningId === item.id) ? "workspace.alreadyAdded" : "common.buttons.add")}
              </button>
              {confirmId === item.id ? <div className="confirm-actions" role="group" aria-label={t("workspace.confirmRemoveSaved")}>
                <span>{t("workspace.removeSavedWarning")}</span>
                <button className="danger" disabled={props.pendingIds.includes(item.id)} onClick={async () => {
                  if (await props.onRemoveSavedMeaning(item.id)) setConfirmId("");
                }}>{t("workspace.confirmRemove")}</button>
                <button className="secondary-button" disabled={props.pendingIds.includes(item.id)}
                  onClick={() => setConfirmId("")}>{t("common.buttons.cancel")}</button>
              </div> : <button className="danger" disabled={props.pendingIds.includes(item.id) || props.busy}
                onClick={() => setConfirmId(item.id)}>{t("common.buttons.remove")}</button>}
            </div>
          </div>)}
          {visible.length === 0 && <EmptyState title={t(props.vocabulary.length ? "workspace.noFilterMatches" : "saved.empty.title")}
            description={t(props.vocabulary.length ? "workspace.changeFilter" : "saved.empty.description")} />}
        </div>
      </div>
    </section>
  );
}
