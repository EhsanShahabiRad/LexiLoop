import { FormEvent, useEffect, useMemo, useState } from "react";
import { api } from "./api/client";
import type {
  CollectionDto,
  CollectionItemDto,
  DictionaryLookupResultDto,
  LanguageDto,
  MeaningDto,
  UserLanguagePairDto,
  UserMeaningDto,
} from "./api/types";
import { AppShell } from "./components/layout/AppShell";
import { FeatureTabs } from "./components/navigation/FeatureTabs";
import { TopNavbar } from "./components/navigation/TopNavbar";
import { CollectionsTab } from "./features/collections/CollectionsTab";
import { DictionaryTab } from "./features/dictionary/DictionaryTab";
import { SavedVocabularyTab } from "./features/vocabulary/SavedVocabularyTab";
import type { FeatureTab, LoadState } from "./shared/appTypes";

function App() {
  const [languages, setLanguages] = useState<LanguageDto[]>([]);
  const [languagePairs, setLanguagePairs] = useState<UserLanguagePairDto[]>([]);
  const [selectedPairId, setSelectedPairId] = useState("");
  const [pairSelectorOpen, setPairSelectorOpen] = useState(false);
  const [draftSourceLanguageId, setDraftSourceLanguageId] = useState("");
  const [draftTargetLanguageId, setDraftTargetLanguageId] = useState("");
  const [pairSelectorMessage, setPairSelectorMessage] = useState("");
  const [lookupText, setLookupText] = useState("house");
  const [lookupResult, setLookupResult] =
    useState<DictionaryLookupResultDto | null>(null);
  const [vocabulary, setVocabulary] = useState<UserMeaningDto[]>([]);
  const [collections, setCollections] = useState<CollectionDto[]>([]);
  const [selectedCollectionId, setSelectedCollectionId] = useState("");
  const [collectionItems, setCollectionItems] = useState<CollectionItemDto[]>(
    [],
  );
  const [newCollectionName, setNewCollectionName] = useState("Travel");
  const [newCollectionTags, setNewCollectionTags] = useState("A1, test");
  const [renameCollectionName, setRenameCollectionName] = useState("");
  const [status, setStatus] = useState<LoadState>("idle");
  const [message, setMessage] = useState("Ready");
  const [activeTab, setActiveTab] = useState<FeatureTab>("dictionary");

  const selectedPair = useMemo(
    () => languagePairs.find((pair) => pair.id === selectedPairId) ?? null,
    [languagePairs, selectedPairId],
  );
  const selectedCollection = useMemo(
    () =>
      collections.find(
        (collection) => collection.id === selectedCollectionId,
      ) ?? null,
    [collections, selectedCollectionId],
  );

  const profileActionLabel =
    "Profile placeholder - authentication is not implemented yet.";
  const hasDraftSource = Boolean(draftSourceLanguageId);
  const hasDraftTarget = Boolean(draftTargetLanguageId);
  const isSameDraftLanguage =
    hasDraftSource && draftSourceLanguageId === draftTargetLanguageId;
  const isPairSelectorInvalid =
    !hasDraftSource || !hasDraftTarget || isSameDraftLanguage;
  const visiblePairSelectorMessage =
    pairSelectorMessage ||
    (isSameDraftLanguage
      ? "Source and target languages must be different."
      : "");

  useEffect(() => {
    void bootstrap();
  }, []);

  useEffect(() => {
    if (selectedPair) {
      setDraftSourceLanguageId(selectedPair.sourceLanguage.id);
      setDraftTargetLanguageId(selectedPair.targetLanguage.id);
      setPairSelectorMessage("");
      return;
    }

    if (languages.length >= 2) {
      setDraftSourceLanguageId(languages[0].id);
      setDraftTargetLanguageId(languages[1].id);
    }
  }, [languages, selectedPair]);

  useEffect(() => {
    setLookupResult(null);
    setSelectedCollectionId("");
    setCollectionItems([]);
    setRenameCollectionName("");

    if (!selectedPairId) {
      setVocabulary([]);
      setCollections([]);
      return;
    }

    void refreshPairData(selectedPairId);
  }, [selectedPairId]);

  useEffect(() => {
    if (!selectedCollectionId) {
      setCollectionItems([]);
      return;
    }

    void refreshCollectionItems(selectedCollectionId);
  }, [selectedCollectionId]);

  async function run<T>(
    action: () => Promise<T>,
    success: string,
  ): Promise<T | null> {
    try {
      setStatus("loading");
      const result = await action();
      setStatus("ready");
      setMessage(success);
      return result;
    } catch (error) {
      setStatus("error");
      setMessage(error instanceof Error ? error.message : "Unexpected error");
      return null;
    }
  }

  async function bootstrap() {
    const result = await run(async () => {
      const [loadedLanguages, loadedPairs] = await Promise.all([
        api.getLanguages(),
        api.getLanguagePairs(),
      ]);
      return { loadedLanguages, loadedPairs };
    }, "Loaded languages and language pairs");

    if (!result) return;

    setLanguages(result.loadedLanguages);
    setLanguagePairs(result.loadedPairs);

    if (result.loadedPairs.length > 0) {
      setSelectedPairId(result.loadedPairs[0].id);
    }
  }

  async function refreshPairData(languagePairId: string) {
    const result = await run(async () => {
      const [loadedVocabulary, loadedCollections] = await Promise.all([
        api.getVocabulary(languagePairId),
        api.getCollections(languagePairId),
      ]);
      return { loadedVocabulary, loadedCollections };
    }, "Loaded vocabulary and collections");

    if (!result) return;

    setVocabulary(result.loadedVocabulary);
    setCollections(result.loadedCollections);

    if (result.loadedCollections.length > 0) {
      setSelectedCollectionId((current) =>
        result.loadedCollections.some((collection) => collection.id === current)
          ? current
          : result.loadedCollections[0].id,
      );
    } else {
      setSelectedCollectionId("");
    }
  }

  async function refreshCollectionItems(collectionId: string) {
    const items = await run(
      () => api.getCollectionItems(collectionId),
      "Collection items refreshed",
    );
    if (items) setCollectionItems(items);
  }

  function changeDraftSourceLanguage(languageId: string) {
    setDraftSourceLanguageId(languageId);
    if (languageId === draftTargetLanguageId) {
      setDraftTargetLanguageId("");
    }
    setPairSelectorMessage("");
  }

  function changeDraftTargetLanguage(languageId: string) {
    setDraftTargetLanguageId(languageId);
    setPairSelectorMessage("");
  }

  async function confirmNavbarLanguagePair(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setPairSelectorMessage("");

    if (!draftSourceLanguageId || !draftTargetLanguageId) {
      setPairSelectorMessage("Choose both languages.");
      return;
    }

    if (draftSourceLanguageId === draftTargetLanguageId) {
      setPairSelectorMessage("Source and target languages must be different.");
      return;
    }

    const existingPair = languagePairs.find(
      (pair) =>
        pair.sourceLanguage.id === draftSourceLanguageId &&
        pair.targetLanguage.id === draftTargetLanguageId,
    );

    if (existingPair) {
      setSelectedPairId(existingPair.id);
      setPairSelectorOpen(false);
      setMessage("Language pair selected");
      return;
    }

    const created = await run(
      () =>
        api.createLanguagePair({
          sourceLanguageId: draftSourceLanguageId,
          targetLanguageId: draftTargetLanguageId,
        }),
      "Language pair created",
    );

    if (!created) return;

    setLanguagePairs((current) =>
      current.some((pair) => pair.id === created.id)
        ? current
        : [...current, created],
    );
    setSelectedPairId(created.id);
    setPairSelectorOpen(false);
  }

  async function lookupDictionary(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selectedPair) return;

    const result = await run(
      () =>
        api.lookupDictionary(
          selectedPair.sourceLanguage.code,
          selectedPair.targetLanguage.code,
          lookupText,
        ),
      "Dictionary lookup completed",
    );

    if (result) setLookupResult(result);
  }

  async function saveMeaning(meaning: MeaningDto) {
    if (!selectedPairId) return;

    const saved = await run(
      () =>
        api.saveMeaning({
          languagePairId: selectedPairId,
          meaningId: meaning.id,
        }),
      "Meaning saved",
    );

    if (saved) await refreshPairData(selectedPairId);
  }

  async function removeSavedMeaning(userMeaningId: string) {
    if (!selectedPairId) return;

    await run(
      () => api.removeUserMeaning(userMeaningId),
      "Saved meaning removed",
    );
    await refreshPairData(selectedPairId);
  }

  async function createCollection(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selectedPairId) return;

    const created = await run(
      () =>
        api.createCollection({
          languagePairId: selectedPairId,
          name: newCollectionName,
          tags: splitTags(newCollectionTags),
        }),
      "Collection created",
    );

    if (created) {
      setSelectedCollectionId(created.id);
      await refreshPairData(selectedPairId);
    }
  }

  async function renameCollection(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selectedCollectionId) return;

    await run(
      () =>
        api.renameCollection(selectedCollectionId, {
          name: renameCollectionName,
        }),
      "Collection renamed",
    );
    if (selectedPairId) await refreshPairData(selectedPairId);
  }

  async function deleteCollection(collectionId: string) {
    if (!selectedPairId) return;

    await run(() => api.deleteCollection(collectionId), "Collection deleted");
    await refreshPairData(selectedPairId);
  }

  async function addItemToCollection(userMeaningId: string) {
    if (!selectedCollectionId) return;

    await run(
      () => api.addCollectionItem(selectedCollectionId, userMeaningId),
      "Saved meaning added to collection",
    );
    await refreshCollectionItems(selectedCollectionId);
  }

  async function removeItemFromCollection(userMeaningId: string) {
    if (!selectedCollectionId) return;

    await run(
      () => api.removeCollectionItem(selectedCollectionId, userMeaningId),
      "Saved meaning removed from collection",
    );
    await refreshCollectionItems(selectedCollectionId);
  }

  function selectCollection(collection: CollectionDto) {
    setSelectedCollectionId(collection.id);
    setRenameCollectionName(collection.name);
  }

  return (
    <div className="app-frame">
      <TopNavbar
        languages={languages}
        selectedPair={selectedPair}
        pairSelectorOpen={pairSelectorOpen}
        draftSourceLanguageId={draftSourceLanguageId}
        draftTargetLanguageId={draftTargetLanguageId}
        pairSelectorMessage={visiblePairSelectorMessage}
        isPairSelectorInvalid={isPairSelectorInvalid}
        profileActionLabel={profileActionLabel}
        onTogglePairSelector={() =>
          setPairSelectorOpen((current) => !current)
        }
        onSubmitPairSelector={confirmNavbarLanguagePair}
        onDraftSourceChange={changeDraftSourceLanguage}
        onDraftTargetChange={changeDraftTargetLanguage}
        onClosePairSelector={() => setPairSelectorOpen(false)}
        onProfileClick={() => setMessage(profileActionLabel)}
      />

      <FeatureTabs activeTab={activeTab} onChange={setActiveTab} />

      <AppShell activeTab={activeTab} status={status} message={message}>
        {activeTab === "dictionary" && (
          <DictionaryTab
            selectedPair={selectedPair}
            lookupText={lookupText}
            lookupResult={lookupResult}
            onLookupTextChange={setLookupText}
            onLookup={lookupDictionary}
            onSaveMeaning={saveMeaning}
          />
        )}

        {activeTab === "saved" && (
          <SavedVocabularyTab
            vocabulary={vocabulary}
            selectedCollectionId={selectedCollectionId}
            onAddToCollection={addItemToCollection}
            onRemoveSavedMeaning={removeSavedMeaning}
          />
        )}

        {activeTab === "collections" && (
          <CollectionsTab
            collections={collections}
            selectedCollection={selectedCollection}
            selectedCollectionId={selectedCollectionId}
            selectedPairId={selectedPairId}
            collectionItems={collectionItems}
            vocabulary={vocabulary}
            newCollectionName={newCollectionName}
            newCollectionTags={newCollectionTags}
            renameCollectionName={renameCollectionName}
            onNewCollectionNameChange={setNewCollectionName}
            onNewCollectionTagsChange={setNewCollectionTags}
            onRenameCollectionNameChange={setRenameCollectionName}
            onSelectCollection={selectCollection}
            onCreateCollection={createCollection}
            onRenameCollection={renameCollection}
            onDeleteCollection={deleteCollection}
            onAddToCollection={addItemToCollection}
            onRemoveFromCollection={removeItemFromCollection}
          />
        )}
      </AppShell>
    </div>
  );
}

function splitTags(value: string): string[] {
  return value
    .split(",")
    .map((tag) => tag.trim())
    .filter(Boolean);
}

export default App;
