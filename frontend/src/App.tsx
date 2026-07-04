import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { AppShell } from "./components/layout/AppShell";
import { FeatureTabs } from "./components/navigation/FeatureTabs";
import { TopNavbar } from "./components/navigation/TopNavbar";
import { useCollections } from "./features/collections/hooks/useCollections";
import { CollectionsTab } from "./features/collections/CollectionsTab";
import { useDictionaryLookup } from "./features/dictionary/hooks/useDictionaryLookup";
import { DictionaryTab } from "./features/dictionary/DictionaryTab";
import { useLanguagePairs } from "./features/languagePairs/hooks/useLanguagePairs";
import { useVocabulary } from "./features/vocabulary/hooks/useVocabulary";
import { SavedVocabularyTab } from "./features/vocabulary/SavedVocabularyTab";
import type { SenseTranslationDto } from "./api/types";
import type { FeatureTab } from "./shared/appTypes";
import { useAsyncStatus } from "./shared/useAsyncStatus";

function App() {
  const { t } = useTranslation();
  const [activeTab, setActiveTab] = useState<FeatureTab>("dictionary");
  const hasBootstrapped = useRef(false);
  const asyncStatus = useAsyncStatus(t("status.ready"));

  const languagePairs = useLanguagePairs({
    run: asyncStatus.run,
    setMessage: asyncStatus.setMessage,
  });
  const dictionary = useDictionaryLookup(
    languagePairs.selectedPair,
    asyncStatus.run,
  );
  const vocabulary = useVocabulary(
    languagePairs.selectedPairId,
    asyncStatus.run,
  );
  const collections = useCollections(
    languagePairs.selectedPairId,
    asyncStatus.run,
  );

  const profileActionLabel =
    t("app.profilePlaceholder");

  useEffect(() => {
    if (hasBootstrapped.current) return;

    hasBootstrapped.current = true;
    void languagePairs.bootstrap();
  }, [languagePairs.bootstrap]);

  useEffect(() => {
    dictionary.resetLookupResult();
    vocabulary.clearVocabulary();
    collections.resetPairScopedCollectionState();

    if (!languagePairs.selectedPairId) return;

    void vocabulary.loadVocabulary(languagePairs.selectedPairId);
    void collections.loadCollections(languagePairs.selectedPairId);
  }, [
    collections.loadCollections,
    collections.resetPairScopedCollectionState,
    dictionary.resetLookupResult,
    languagePairs.selectedPairId,
    vocabulary.clearVocabulary,
    vocabulary.loadVocabulary,
  ]);

  useEffect(() => {
    void collections.refreshCollectionItems();
  }, [collections.refreshCollectionItems, collections.selectedCollectionId]);

  async function saveMeaning(translation: SenseTranslationDto) {
    const saved = await vocabulary.saveMeaning(translation);
    if (saved) await collections.loadCollections(languagePairs.selectedPairId);
  }

  async function removeSavedMeaning(userMeaningId: string) {
    const removed = await vocabulary.removeSavedMeaning(userMeaningId);
    if (!removed) return;

    await collections.loadCollections(languagePairs.selectedPairId);
    await collections.refreshCollectionItems();
  }

  return (
    <div className="app-frame">
      <TopNavbar
        languages={languagePairs.languages}
        selectedPair={languagePairs.selectedPair}
        pairSelectorOpen={languagePairs.pairSelectorOpen}
        draftSourceLanguageId={languagePairs.draftSourceLanguageId}
        draftTargetLanguageId={languagePairs.draftTargetLanguageId}
        pairSelectorMessage={languagePairs.visiblePairSelectorMessage}
        isPairSelectorInvalid={languagePairs.isPairSelectorInvalid}
        profileActionLabel={profileActionLabel}
        onTogglePairSelector={() =>
          languagePairs.setPairSelectorOpen((current) => !current)
        }
        onSubmitPairSelector={languagePairs.confirmNavbarLanguagePair}
        onDraftSourceChange={languagePairs.changeDraftSourceLanguage}
        onDraftTargetChange={languagePairs.changeDraftTargetLanguage}
        onClosePairSelector={() => languagePairs.setPairSelectorOpen(false)}
        onProfileClick={() => asyncStatus.setMessage(profileActionLabel)}
      />

      <FeatureTabs activeTab={activeTab} onChange={setActiveTab} />

      <AppShell
        activeTab={activeTab}
        status={asyncStatus.status}
        message={asyncStatus.message}
      >
        {activeTab === "dictionary" && (
          <DictionaryTab
            selectedPair={languagePairs.selectedPair}
            lookupText={dictionary.lookupText}
            lookupResult={dictionary.lookupResult}
            hasLookupAttempted={dictionary.hasLookupAttempted}
            recentSearches={dictionary.recentSearches}
            status={asyncStatus.status}
            message={asyncStatus.message}
            onLookupTextChange={dictionary.setLookupText}
            onLookup={dictionary.lookupDictionary}
            onRecentSearch={dictionary.lookupRecentSearch}
            onSaveMeaning={saveMeaning}
          />
        )}

        {activeTab === "saved" && (
          <SavedVocabularyTab
            vocabulary={vocabulary.vocabulary}
            selectedCollectionId={collections.selectedCollectionId}
            onAddToCollection={collections.addItemToCollection}
            onRemoveSavedMeaning={removeSavedMeaning}
          />
        )}

        {activeTab === "collections" && (
          <CollectionsTab
            collections={collections.collections}
            selectedCollection={collections.selectedCollection}
            selectedCollectionId={collections.selectedCollectionId}
            selectedPairId={languagePairs.selectedPairId}
            collectionItems={collections.collectionItems}
            vocabulary={vocabulary.vocabulary}
            newCollectionName={collections.newCollectionName}
            newCollectionTags={collections.newCollectionTags}
            renameCollectionName={collections.renameCollectionName}
            onNewCollectionNameChange={collections.setNewCollectionName}
            onNewCollectionTagsChange={collections.setNewCollectionTags}
            onRenameCollectionNameChange={collections.setRenameCollectionName}
            onSelectCollection={collections.selectCollection}
            onCreateCollection={collections.createCollection}
            onRenameCollection={collections.renameCollection}
            onDeleteCollection={collections.deleteCollection}
            onAddToCollection={collections.addItemToCollection}
            onRemoveFromCollection={collections.removeItemFromCollection}
          />
        )}
      </AppShell>
    </div>
  );
}

export default App;
