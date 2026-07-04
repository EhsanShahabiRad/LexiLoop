import { useTranslation } from "react-i18next";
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
  const { t } = useTranslation();

  return (
    <section className="tab-panel saved-view">
      <div className="panel primary-panel">
        <div className="panel-title">
          <h2>{t("saved.title")}</h2>
          <span>{t("saved.count", { count: vocabulary.length })}</span>
        </div>
        <div className="table-list">
          {vocabulary.map((item) => (
            <div className="data-row" key={item.id}>
              <div>
                <strong>{item.wordText}</strong>
                <span>{item.translationText}</span>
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
                  {t("common.buttons.add")}
                </button>
                <button
                  type="button"
                  className="danger"
                  onClick={() => void onRemoveSavedMeaning(item.id)}
                >
                  {t("common.buttons.remove")}
                </button>
              </div>
            </div>
          ))}
          {vocabulary.length === 0 && (
            <EmptyState
              title={t("saved.empty.title")}
              description={t("saved.empty.description")}
            />
          )}
        </div>
      </div>
    </section>
  );
}
