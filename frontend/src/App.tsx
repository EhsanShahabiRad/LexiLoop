import { FormEvent, useEffect, useMemo, useState } from "react";
import { api } from "./api/client";
import type {
  CollectionDto,
  CollectionItemDto,
  DictionaryLookupResultDto,
  LanguageDto,
  MeaningDto,
  UserLanguagePairDto,
  UserMeaningDto
} from "./api/types";

type LoadState = "idle" | "loading" | "ready" | "error";

function App() {
  const [languages, setLanguages] = useState<LanguageDto[]>([]);
  const [languagePairs, setLanguagePairs] = useState<UserLanguagePairDto[]>([]);
  const [selectedPairId, setSelectedPairId] = useState("");
  const [sourceLanguageId, setSourceLanguageId] = useState("");
  const [targetLanguageId, setTargetLanguageId] = useState("");
  const [lookupText, setLookupText] = useState("house");
  const [lookupResult, setLookupResult] = useState<DictionaryLookupResultDto | null>(null);
  const [vocabulary, setVocabulary] = useState<UserMeaningDto[]>([]);
  const [collections, setCollections] = useState<CollectionDto[]>([]);
  const [selectedCollectionId, setSelectedCollectionId] = useState("");
  const [collectionItems, setCollectionItems] = useState<CollectionItemDto[]>([]);
  const [newCollectionName, setNewCollectionName] = useState("Travel");
  const [newCollectionTags, setNewCollectionTags] = useState("A1, test");
  const [renameCollectionName, setRenameCollectionName] = useState("");
  const [status, setStatus] = useState<LoadState>("idle");
  const [message, setMessage] = useState("Ready");

  const selectedPair = useMemo(
    () => languagePairs.find((pair) => pair.id === selectedPairId) ?? null,
    [languagePairs, selectedPairId]
  );
  const selectedCollection = useMemo(
    () => collections.find((collection) => collection.id === selectedCollectionId) ?? null,
    [collections, selectedCollectionId]
  );

  useEffect(() => {
    void bootstrap();
  }, []);

  useEffect(() => {
    if (!selectedPairId) {
      setVocabulary([]);
      setCollections([]);
      setSelectedCollectionId("");
      setCollectionItems([]);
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

  async function run<T>(action: () => Promise<T>, success: string): Promise<T | null> {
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
        api.getLanguagePairs()
      ]);
      return { loadedLanguages, loadedPairs };
    }, "Loaded languages and language pairs");

    if (!result) return;

    setLanguages(result.loadedLanguages);
    setLanguagePairs(result.loadedPairs);

    if (result.loadedLanguages.length >= 2) {
      setSourceLanguageId(result.loadedLanguages[0].id);
      setTargetLanguageId(result.loadedLanguages[1].id);
    }

    if (result.loadedPairs.length > 0) {
      setSelectedPairId(result.loadedPairs[0].id);
    }
  }

  async function refreshLanguagePairs(selectId?: string) {
    const pairs = await run(api.getLanguagePairs, "Language pairs refreshed");
    if (!pairs) return;

    setLanguagePairs(pairs);
    if (selectId) {
      setSelectedPairId(selectId);
    } else if (!selectedPairId && pairs.length > 0) {
      setSelectedPairId(pairs[0].id);
    }
  }

  async function refreshPairData(languagePairId: string) {
    const result = await run(async () => {
      const [loadedVocabulary, loadedCollections] = await Promise.all([
        api.getVocabulary(languagePairId),
        api.getCollections(languagePairId)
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
          : result.loadedCollections[0].id
      );
    } else {
      setSelectedCollectionId("");
    }
  }

  async function refreshCollectionItems(collectionId: string) {
    const items = await run(
      () => api.getCollectionItems(collectionId),
      "Collection items refreshed"
    );
    if (items) setCollectionItems(items);
  }

  async function createLanguagePair(event: FormEvent) {
    event.preventDefault();
    const created = await run(
      () =>
        api.createLanguagePair({
          sourceLanguageId,
          targetLanguageId
        }),
      "Language pair created"
    );
    if (created) await refreshLanguagePairs(created.id);
  }

  async function lookupDictionary(event: FormEvent) {
    event.preventDefault();
    if (!selectedPair) return;

    const result = await run(
      () =>
        api.lookupDictionary(
          selectedPair.sourceLanguage.code,
          selectedPair.targetLanguage.code,
          lookupText
        ),
      "Dictionary lookup completed"
    );

    if (result) setLookupResult(result);
  }

  async function saveMeaning(meaning: MeaningDto) {
    if (!selectedPairId) return;

    const saved = await run(
      () => api.saveMeaning({ languagePairId: selectedPairId, meaningId: meaning.id }),
      "Meaning saved"
    );

    if (saved) await refreshPairData(selectedPairId);
  }

  async function removeSavedMeaning(userMeaningId: string) {
    if (!selectedPairId) return;

    await run(() => api.removeUserMeaning(userMeaningId), "Saved meaning removed");
    await refreshPairData(selectedPairId);
  }

  async function createCollection(event: FormEvent) {
    event.preventDefault();
    if (!selectedPairId) return;

    const created = await run(
      () =>
        api.createCollection({
          languagePairId: selectedPairId,
          name: newCollectionName,
          tags: splitTags(newCollectionTags)
        }),
      "Collection created"
    );

    if (created) {
      setSelectedCollectionId(created.id);
      await refreshPairData(selectedPairId);
    }
  }

  async function renameCollection(event: FormEvent) {
    event.preventDefault();
    if (!selectedCollectionId) return;

    await run(
      () => api.renameCollection(selectedCollectionId, { name: renameCollectionName }),
      "Collection renamed"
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
      "Saved meaning added to collection"
    );
    await refreshCollectionItems(selectedCollectionId);
  }

  async function removeItemFromCollection(userMeaningId: string) {
    if (!selectedCollectionId) return;

    await run(
      () => api.removeCollectionItem(selectedCollectionId, userMeaningId),
      "Saved meaning removed from collection"
    );
    await refreshCollectionItems(selectedCollectionId);
  }

  return (
    <main className="app-shell">
      <header className="topbar">
        <div>
          <h1>LexiLoop MVP Console</h1>
          <p>Manual test workspace for the current backend flows.</p>
        </div>
        <div className={`status ${status}`}>{message}</div>
      </header>

      <section className="panel">
        <div className="panel-title">
          <h2>Languages</h2>
          <button type="button" onClick={() => void bootstrap()}>
            Refresh
          </button>
        </div>
        <div className="language-grid">
          {languages.map((language) => (
            <div className="language-row" key={language.id}>
              <strong>{language.code}</strong>
              <span>{language.name}</span>
              <small>{language.nativeName ?? "No native name"}</small>
            </div>
          ))}
        </div>
      </section>

      <section className="two-column">
        <div className="panel">
          <div className="panel-title">
            <h2>Language Pairs</h2>
          </div>
          <form className="inline-form" onSubmit={(event) => void createLanguagePair(event)}>
            <label>
              Source
              <select value={sourceLanguageId} onChange={(event) => setSourceLanguageId(event.target.value)}>
                {languages.map((language) => (
                  <option key={language.id} value={language.id}>
                    {language.code} - {language.name}
                  </option>
                ))}
              </select>
            </label>
            <label>
              Target
              <select value={targetLanguageId} onChange={(event) => setTargetLanguageId(event.target.value)}>
                {languages.map((language) => (
                  <option key={language.id} value={language.id}>
                    {language.code} - {language.name}
                  </option>
                ))}
              </select>
            </label>
            <button type="submit">Create Pair</button>
          </form>
          <div className="list">
            {languagePairs.map((pair) => (
              <button
                className={pair.id === selectedPairId ? "list-row selected" : "list-row"}
                key={pair.id}
                type="button"
                onClick={() => setSelectedPairId(pair.id)}
              >
                <span>
                  {pair.sourceLanguage.code} -> {pair.targetLanguage.code}
                </span>
                <small>{shortId(pair.id)}</small>
              </button>
            ))}
          </div>
        </div>

        <div className="panel">
          <div className="panel-title">
            <h2>Dictionary Lookup</h2>
          </div>
          <form className="inline-form" onSubmit={(event) => void lookupDictionary(event)}>
            <label>
              Text
              <input value={lookupText} onChange={(event) => setLookupText(event.target.value)} />
            </label>
            <button type="submit" disabled={!selectedPair}>
              Lookup
            </button>
          </form>
          {lookupResult && (
            <div className="result-block">
              <div className="muted-line">
                {lookupResult.sourceLanguage} -> {lookupResult.targetLanguage}
                {lookupResult.isCached ? " cached" : " new"}
              </div>
              <h3>{lookupResult.text}</h3>
              {lookupResult.meanings.length === 0 && <p>No meanings returned.</p>}
              {lookupResult.meanings.map((meaning) => (
                <div className="meaning-row" key={meaning.id}>
                  <div>
                    <strong>{meaning.meaningText}</strong>
                    <small>{meaning.partOfSpeechName}</small>
                  </div>
                  <button type="button" onClick={() => void saveMeaning(meaning)}>
                    Save
                  </button>
                </div>
              ))}
            </div>
          )}
        </div>
      </section>

      <section className="two-column wide-left">
        <div className="panel">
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
                    {item.sourceLanguageCode} -> {item.targetLanguageCode} | {item.learningStatus}
                  </small>
                </div>
                <div className="row-actions">
                  <button type="button" disabled={!selectedCollectionId} onClick={() => void addItemToCollection(item.id)}>
                    Add
                  </button>
                  <button type="button" className="danger" onClick={() => void removeSavedMeaning(item.id)}>
                    Remove
                  </button>
                </div>
              </div>
            ))}
          </div>
        </div>

        <div className="panel">
          <div className="panel-title">
            <h2>Collections</h2>
          </div>
          <form className="stack-form" onSubmit={(event) => void createCollection(event)}>
            <label>
              Name
              <input value={newCollectionName} onChange={(event) => setNewCollectionName(event.target.value)} />
            </label>
            <label>
              Tags
              <input value={newCollectionTags} onChange={(event) => setNewCollectionTags(event.target.value)} />
            </label>
            <button type="submit" disabled={!selectedPairId}>
              Create Collection
            </button>
          </form>
          <div className="list">
            {collections.map((collection) => (
              <button
                className={collection.id === selectedCollectionId ? "list-row selected" : "list-row"}
                key={collection.id}
                type="button"
                onClick={() => {
                  setSelectedCollectionId(collection.id);
                  setRenameCollectionName(collection.name);
                }}
              >
                <span>
                  {collection.name}
                  {collection.isSystem ? " | system" : ""}
                </span>
                <small>{collection.tags.join(", ") || collection.kind}</small>
              </button>
            ))}
          </div>
          <form className="inline-form" onSubmit={(event) => void renameCollection(event)}>
            <label>
              Rename
              <input
                value={renameCollectionName}
                onChange={(event) => setRenameCollectionName(event.target.value)}
                placeholder={selectedCollection?.name ?? "Select a collection"}
              />
            </label>
            <button type="submit" disabled={!selectedCollection || selectedCollection.isSystem}>
              Rename
            </button>
          </form>
          <button
            type="button"
            className="danger full-width"
            disabled={!selectedCollection || selectedCollection.isSystem}
            onClick={() => selectedCollection && void deleteCollection(selectedCollection.id)}
          >
            Delete Selected Collection
          </button>
        </div>
      </section>

      <section className="panel">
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
              <button type="button" onClick={() => void removeItemFromCollection(item.userMeaningId)}>
                Remove from Collection
              </button>
            </div>
          ))}
        </div>
      </section>
    </main>
  );
}

function splitTags(value: string): string[] {
  return value
    .split(",")
    .map((tag) => tag.trim())
    .filter(Boolean);
}

function shortId(value: string): string {
  return value.slice(0, 8);
}

export default App;
