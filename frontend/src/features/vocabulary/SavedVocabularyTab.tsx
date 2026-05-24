import type { UserMeaningDto } from "../../api/types";
import { EmptyState } from "../../components/ui/EmptyState";

type SavedVocabularyTabProps = {
  vocabulary: UserMeaningDto[];
  selectedCollectionId: string;
  onAddToCollection: (userMeaningId: string) => void | Promise<unknown>;
  onRemoveSavedMeaning: (userMeaningId: string) => void | Promise<unknown>;
};

export function SavedVocabularyTab({
  vocabulary,
  selectedCollectionId,
  onAddToCollection,
  onRemoveSavedMeaning,
}: SavedVocabularyTabProps) {
  return (
    <section className="tab-panel saved-view">
      <div className="panel primary-panel">
        <div className="panel-title">
          <h2>Saved Vocabulary</h2>
          <span>{vocabulary.length} saved</span>
        </div>
        <div className="table-list">
          {vocabulary.map((item) => (
            <div className="data-row" key={item.id}>
              <div>
                <strong>{item.wordText}</strong>
                <span>{item.meaningText}</span>
                <small>
                  {item.sourceLanguageCode} <span aria-hidden="true">&rarr;</span>{" "}
                  {item.targetLanguageCode}
                </small>
              </div>
              <div className="row-actions">
                <button
                  type="button"
                  disabled={!selectedCollectionId}
                  onClick={() => void onAddToCollection(item.id)}
                >
                  Add
                </button>
                <button
                  type="button"
                  className="danger"
                  onClick={() => void onRemoveSavedMeaning(item.id)}
                >
                  Remove
                </button>
              </div>
            </div>
          ))}
          {vocabulary.length === 0 && (
            <EmptyState
              title="No saved words yet."
              description="Look up a word in Dictionary and save a meaning."
            />
          )}
        </div>
      </div>
    </section>
  );
}
