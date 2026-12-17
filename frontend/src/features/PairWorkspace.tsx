import { ReviewTab } from "./learning/ReviewTab";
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
  return <div hidden={activeTab === "profile"} className="tab-panel">
    {activeTab !== "collections" && activeTab !== "review" && <div className={activeTab === "dictionary" && vocabulary.status === "ready" ? "visually-hidden" : undefined}><StatusMessage status={vocabulary.status}
      message={vocabulary.status === "loading" ? t("listView.loadingWords") : vocabulary.message} compact /></div>}
    {vocabulary.status === "error" && <button onClick={() => void vocabulary.loadVocabulary()}>{t("listView.retryData")}</button>}
    {activeTab !== "dictionary" && activeTab !== "review" && <>
      <StatusMessage status={collections.status} message={collections.status === "loading" ? t("workspace.loadingCollections") : collections.message} compact />
      {collections.status === "error" && <button onClick={() => void collections.loadCollections()}>{t("workspace.retryCollections")}</button>}
    </>}
    {activeTab === "dictionary" && <DictionaryTab {...dictionary} pair={pair}
      onLookupTextChange={dictionary.setLookupText} onQueryLanguageChange={dictionary.setQueryLanguage}
      onLookup={dictionary.lookupDictionary} onRecentSearch={dictionary.lookupRecentSearch}
      onRemoveRecent={dictionary.removeRecentSearch} onClearRecent={dictionary.clearRecentSearches}
      onSearchWord={dictionary.searchWord} onBackToHome={dictionary.backToHome}
      actions={{ vocabulary: vocabulary.vocabulary, savingIds: vocabulary.pendingIds,
        canSave: vocabulary.status === "ready" || vocabulary.status === "error",
        save: async (translation, collectionId) => { const saved = await vocabulary.saveMeaning(translation, collectionId);
          if (saved) await collections.refreshCollectionItems(); return saved; },
        collections: collections.collections, collectionsBusy: collections.busy, collectionsStatus: collections.status,
        collectionMessage: collections.message,
        createCollection: collections.createNamedCollection, reloadCollections: collections.loadCollections,
        readCollectionItems: client.getCollectionItems, removeFromCollection: collections.removeSavedFromCollection }} />}
    {activeTab === "saved" && <>
      {collections.selectedCollectionId && collections.itemsStatus === "error" && <div>
        <StatusMessage status="error" message={collections.itemsMessage} compact />
        <button onClick={() => void collections.refreshCollectionItems()}>{t("auth.retry")}</button>
      </div>}
      <SavedVocabularyTab vocabulary={vocabulary.vocabulary}
      collections={collections.collections} selectedCollectionId={collections.selectedCollectionId}
      collectionItems={collections.collectionItems} busy={collections.busy}
      collectionItemsStatus={collections.itemsStatus}
      onSelectCollection={id => {
        if (id && id !== collections.selectedCollectionId) collections.selectCollection(id);
      }}
      onRemoveFromCollection={id => collections.removeSavedFromCollection(collections.selectedCollectionId, id)} /></>}
    {activeTab === "collections" && <CollectionsTab model={collections} />}
    {activeTab === "review" && <ReviewTab pair={pair} client={client} onMembershipChange={collections.refreshCollectionItems} />}
  </div>;
}
