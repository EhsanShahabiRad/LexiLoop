import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type {
  CollectionDto,
  CollectionItemDto,
  UserMeaningDto,
} from "../../api/types";
import { EmptyState } from "../../components/ui/EmptyState";

type CollectionsTabProps = {
  collections: CollectionDto[];
  selectedCollection: CollectionDto | null;
  selectedCollectionId: string;
  selectedPairId: string;
  collectionItems: CollectionItemDto[];
  vocabulary: UserMeaningDto[];
  newCollectionName: string;
  newCollectionTags: string;
  renameCollectionName: string;
  onNewCollectionNameChange: (value: string) => void;
  onNewCollectionTagsChange: (value: string) => void;
  onRenameCollectionNameChange: (value: string) => void;
  onSelectCollection: (collection: CollectionDto) => void;
  onCreateCollection: (event: FormEvent<HTMLFormElement>) => void | Promise<unknown>;
  onRenameCollection: (event: FormEvent<HTMLFormElement>) => void | Promise<unknown>;
  onDeleteCollection: (collectionId: string) => void | Promise<unknown>;
  onAddToCollection: (userMeaningId: string) => void | Promise<unknown>;
  onRemoveFromCollection: (userMeaningId: string) => void | Promise<unknown>;
};

export function CollectionsTab({
  collections,
  selectedCollection,
  selectedCollectionId,
  selectedPairId,
  collectionItems,
  vocabulary,
  newCollectionName,
  newCollectionTags,
  renameCollectionName,
  onNewCollectionNameChange,
  onNewCollectionTagsChange,
  onRenameCollectionNameChange,
  onSelectCollection,
  onCreateCollection,
  onRenameCollection,
  onDeleteCollection,
  onAddToCollection,
  onRemoveFromCollection,
}: CollectionsTabProps) {
  const { t } = useTranslation();

  return (
    <section className="tab-panel collections-view">
      <div className="panel collection-manager">
        <div className="panel-title">
          <h2>{t("collections.title")}</h2>
          <span>{t("collections.count", { count: collections.length })}</span>
        </div>
        <form
          className="stack-form"
          onSubmit={(event) => void onCreateCollection(event)}
        >
          <label>
            {t("collections.fields.name")}
            <input
              value={newCollectionName}
              onChange={(event) => onNewCollectionNameChange(event.target.value)}
            />
          </label>
          <label>
            {t("collections.fields.tags")}
            <input
              value={newCollectionTags}
              onChange={(event) => onNewCollectionTagsChange(event.target.value)}
            />
          </label>
          <button type="submit" disabled={!selectedPairId}>
            {t("collections.actions.create")}
          </button>
        </form>
        <div className="list">
          {collections.map((collection) => (
            <button
              className={
                collection.id === selectedCollectionId
                  ? "list-row selected"
                  : "list-row"
              }
              key={collection.id}
              type="button"
              onClick={() => onSelectCollection(collection)}
            >
              <span>
                {collection.name}
                {collection.isSystem ? ` | ${t("common.states.system")}` : ""}
              </span>
              <small>{collection.tags.join(", ") || collection.kind}</small>
            </button>
          ))}
        </div>
        <form
          className="inline-form rename-form"
          onSubmit={(event) => void onRenameCollection(event)}
        >
          <label>
            {t("collections.forms.rename")}
            <input
              value={renameCollectionName}
              onChange={(event) => onRenameCollectionNameChange(event.target.value)}
              placeholder={
                selectedCollection?.name ??
                t("collections.placeholders.selectCollection")
              }
            />
          </label>
          <button
            type="submit"
            disabled={!selectedCollection || selectedCollection.isSystem}
          >
            {t("common.buttons.rename")}
          </button>
        </form>
        <button
          type="button"
          className="danger full-width"
          disabled={!selectedCollection || selectedCollection.isSystem}
          onClick={() =>
            selectedCollection && void onDeleteCollection(selectedCollection.id)
          }
        >
          {t("collections.actions.deleteSelected")}
        </button>
      </div>

      <div className="panel collection-items-panel">
        <div className="panel-title">
          <h2>{t("collections.sections.items")}</h2>
          <span>
            {selectedCollection?.name ?? t("collections.states.noSelection")}
          </span>
        </div>
        <div className="table-list compact">
          {collectionItems.map((item) => (
            <div className="data-row" key={item.id}>
              <div>
                <strong>{item.wordText}</strong>
                <span>{item.translationText}</span>
                <small>{item.learningStatus}</small>
              </div>
              <button
                type="button"
                onClick={() => void onRemoveFromCollection(item.userMeaningId)}
              >
                {t("collections.actions.removeFromCollection")}
              </button>
            </div>
          ))}
          {collectionItems.length === 0 && (
            <EmptyState
              title={t("collections.empty.itemsTitle")}
              description={t("collections.empty.itemsDescription")}
            />
          )}
        </div>
      </div>

      <div className="panel add-to-collection-panel">
        <div className="panel-title">
          <h2>{t("collections.sections.addSaved")}</h2>
          <span>
            {selectedCollection?.name ??
              t("collections.placeholders.selectCollection")}
          </span>
        </div>
        <div className="table-list compact">
          {vocabulary.map((item) => (
            <div className="data-row" key={item.id}>
              <div>
                <strong>{item.wordText}</strong>
                <span>{item.translationText}</span>
              </div>
              <button
                type="button"
                disabled={!selectedCollectionId}
                onClick={() => void onAddToCollection(item.id)}
              >
                {t("common.buttons.add")}
              </button>
            </div>
          ))}
          {vocabulary.length === 0 && (
            <EmptyState
              title={t("collections.empty.savedTitle")}
              description={t("collections.empty.savedDescription")}
            />
          )}
        </div>
      </div>
    </section>
  );
}
