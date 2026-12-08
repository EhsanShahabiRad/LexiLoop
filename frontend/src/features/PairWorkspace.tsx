import type { ApiClient } from "../api/client";
import type { UserLanguagePairDto } from "../api/types";
import type { FeatureTab } from "../shared/appTypes";
import { useTranslation } from "react-i18next";
import { StatusMessage } from "../components/ui/StatusMessage";
import { DictionaryTab } from "./dictionary/DictionaryTab";
import { useDictionaryLookup } from "./dictionary/hooks/useDictionaryLookup";
import { SavedVocabularyTab } from "./vocabulary/SavedVocabularyTab";
import { useVocabulary } from "./vocabulary/hooks/useVocabulary";
import { CollectionsTab } from "./collections/CollectionsTab";
import { useCollections } from "./collections/hooks/useCollections";

export function PairWorkspace({ pair, userId, activeTab, client }: {
  pair: UserLanguagePairDto; userId: string; activeTab: FeatureTab; client: ApiClient;
}) {
  const { t } = useTranslation();
  const dictionary = useDictionaryLookup(pair, userId, client);
  const vocabulary = useVocabulary(pair.id, client);
  const collections = useCollections(pair.id, client);
  const vocabularyReady = vocabulary.status === "ready";
  return <div hidden={activeTab === "profile"} className="tab-panel">
    {activeTab !== "collections" && <div className={activeTab === "dictionary" && vocabulary.status === "ready" ? "visually-hidden" : undefined}><StatusMessage status={vocabulary.status}
      message={vocabulary.status === "loading" ? t("workspace.loadingSaved") : vocabulary.message} compact /></div>}
    {vocabulary.status === "error" && <button onClick={() => void vocabulary.loadVocabulary()}>{t("workspace.retrySaved")}</button>}
    {activeTab !== "dictionary" && <>
      <StatusMessage status={collections.status} message={collections.status === "loading" ? t("workspace.loadingCollections") : collections.message} compact />
      {collections.status === "error" && <button onClick={() => void collections.loadCollections()}>{t("workspace.retryCollections")}</button>}
    </>}
    {activeTab === "dictionary" && <DictionaryTab {...dictionary} pair={pair}
      onLookupTextChange={dictionary.setLookupText} onQueryLanguageChange={dictionary.setQueryLanguage}
      onLookup={dictionary.lookupDictionary} onRecentSearch={dictionary.lookupRecentSearch}
      onRemoveRecent={dictionary.removeRecentSearch} onClearRecent={dictionary.clearRecentSearches}
      onSearchWord={dictionary.searchWord} onBackToHome={dictionary.backToHome}
      actions={{ vocabulary: vocabulary.vocabulary, savingIds: vocabulary.pendingIds, canSave: vocabularyReady,
        save: async translation => { const saved = await vocabulary.saveMeaning(translation);
          if (saved) await collections.refreshCollectionItems(); return saved; },
        collections: collections.collections, collectionItems: collections.collectionItems, selectedCollectionId: collections.selectedCollectionId,
        collectionsBusy: collections.busy, canUseCollections: collections.collections.length > 0 && collections.status !== "loading" && vocabularyReady,
        collectionMessage: collections.message,
        addToCollection: async (collectionId, meaningId) => {
          if (!vocabulary.vocabulary.some(v => v.id === meaningId && v.languagePairId === pair.id)) return false;
          return collections.addSavedToCollection(collectionId, meaningId);
        } }} />}
    {activeTab === "saved" && <>
      {collections.itemsStatus === "error" && <div>
        <StatusMessage status="error" message={collections.itemsMessage} compact />
        <button onClick={() => void collections.refreshCollectionItems()}>{t("auth.retry")}</button>
      </div>}
      <SavedVocabularyTab vocabulary={vocabulary.vocabulary}
      collections={collections.collections} selectedCollectionId={collections.selectedCollectionId}
      collectionItems={collections.collectionItems} busy={collections.busy} pendingIds={vocabulary.pendingIds}
      canUseCollections={collections.itemsStatus === "ready" && vocabularyReady}
      onSelectCollection={collections.selectCollection} onAddToCollection={collections.addItemToCollection}
      onRemoveSavedMeaning={async id => {
        const removed = await vocabulary.removeSavedMeaning(id);
        if (removed) {
          collections.forgetMeaning(id);
          await collections.refreshCollectionItems();
        }
        return removed;
      }} /></>}
    {activeTab === "collections" && <CollectionsTab model={collections}
      vocabulary={vocabulary.vocabulary} vocabularyReady={vocabularyReady} />}
  </div>;
}
