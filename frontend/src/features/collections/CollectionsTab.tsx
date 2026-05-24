import type { FormEvent } from "react";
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
  return (
    <section className="tab-panel collections-view">
      <div className="panel collection-manager">
        <div className="panel-title">
          <h2>Collections</h2>
          <span>{collections.length} total</span>
        </div>
        <form
          className="stack-form"
          onSubmit={(event) => void onCreateCollection(event)}
        >
          <label>
            Name
            <input
              value={newCollectionName}
              onChange={(event) => onNewCollectionNameChange(event.target.value)}
            />
          </label>
          <label>
            Tags
            <input
              value={newCollectionTags}
              onChange={(event) => onNewCollectionTagsChange(event.target.value)}
            />
          </label>
          <button type="submit" disabled={!selectedPairId}>
            Create Collection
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
                {collection.isSystem ? " | system" : ""}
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
            Rename
            <input
              value={renameCollectionName}
              onChange={(event) => onRenameCollectionNameChange(event.target.value)}
              placeholder={selectedCollection?.name ?? "Select a collection"}
            />
          </label>
          <button
            type="submit"
            disabled={!selectedCollection || selectedCollection.isSystem}
          >
            Rename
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
          Delete Selected Collection
        </button>
      </div>

      <div className="panel collection-items-panel">
        <div className="panel-title">
          <h2>Collection Items</h2>
          <span>{selectedCollection?.name ?? "No collection selected"}</span>
        </div>
        <div className="table-list compact">
          {collectionItems.map((item) => (
            <div className="data-row" key={item.id}>
              <div>
                <strong>{item.wordText}</strong>
                <span>{item.meaningText}</span>
                <small>{item.learningStatus}</small>
              </div>
              <button
                type="button"
                onClick={() => void onRemoveFromCollection(item.userMeaningId)}
              >
                Remove from Collection
              </button>
            </div>
          ))}
          {collectionItems.length === 0 && (
            <EmptyState
              title="No items here yet."
              description="Add saved vocabulary to this collection."
            />
          )}
        </div>
      </div>

      <div className="panel add-to-collection-panel">
        <div className="panel-title">
          <h2>Add Saved Meanings</h2>
          <span>{selectedCollection?.name ?? "Select a collection"}</span>
        </div>
        <div className="table-list compact">
          {vocabulary.map((item) => (
            <div className="data-row" key={item.id}>
              <div>
                <strong>{item.wordText}</strong>
                <span>{item.meaningText}</span>
              </div>
              <button
                type="button"
                disabled={!selectedCollectionId}
                onClick={() => void onAddToCollection(item.id)}
              >
                Add
              </button>
            </div>
          ))}
          {vocabulary.length === 0 && (
            <EmptyState
              title="No saved vocabulary yet."
              description="Save words from Dictionary before organizing them."
            />
          )}
        </div>
      </div>
    </section>
  );
}
