import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { ApiClient } from "../../../api/client";
import type { CollectionDto, CollectionItemDto } from "../../../api/types";
import { useAsyncStatus } from "../../../shared/useAsyncStatus";

export function useCollections(pairId: string, client: ApiClient) {
  const { t } = useTranslation();
  const state = useAsyncStatus();
  const itemState = useAsyncStatus();
  const [collections, setCollections] = useState<CollectionDto[]>([]);
  const [selectedCollectionId, setSelectedCollectionId] = useState("");
  const [collectionItems, setCollectionItems] = useState<CollectionItemDto[]>([]);
  const [newCollectionName, setNewCollectionName] = useState("");
  const [newCollectionTags, setNewCollectionTags] = useState("");
  const [renameCollectionName, setRenameCollectionName] = useState("");
  const [busy, setBusy] = useState(false);
  const mutation = useRef(false);
  const alive = useRef(true);
  const reads = useRef(0);
  const listReads = useRef(0);
  const selectedRef = useRef("");
  const selectedCollection = collections.find(item => item.id === selectedCollectionId) ?? null;
  useEffect(() => { alive.current = true; return () => {
    alive.current = false; reads.current++; listReads.current++;
  }; }, []);

  const loadCollections = useCallback(async () => {
    const ticket = ++listReads.current;
    const loaded = await state.run(() => client.getCollections(pairId), t("status.loadedCollections"));
    if (!loaded || !alive.current || listReads.current !== ticket) return;
    setCollections(loaded);
    setSelectedCollectionId(current => loaded.some(item => item.id === current)
      ? current : (loaded.find(item => item.isSystem) ?? loaded[0])?.id ?? "");
  }, [client, pairId, state.run, t]);
  useEffect(() => { void loadCollections(); }, [loadCollections]);
  useEffect(() => { setRenameCollectionName(selectedCollection?.name ?? ""); },
    [selectedCollection?.id, selectedCollection?.name]);

  const refreshCollectionItems = useCallback(async () => {
    const ticket = ++reads.current;
    const id = selectedRef.current;
    setCollectionItems([]);
    if (!id) return;
    const loaded = await itemState.run(() => client.getCollectionItems(id), t("status.collectionItemsRefreshed"));
    if (loaded && alive.current && reads.current === ticket && selectedRef.current === id)
      setCollectionItems(loaded);
  }, [client, itemState.run, t]);
  useEffect(() => {
    selectedRef.current = selectedCollectionId;
    void refreshCollectionItems();
  }, [selectedCollectionId, refreshCollectionItems]);

  function selectCollection(id: string) {
    if (id === selectedRef.current) return;
    selectedRef.current = id;
    reads.current++;
    setCollectionItems([]);
    setSelectedCollectionId(id);
  }

  async function mutate<T>(action: () => Promise<T>, apply: (value: T) => void, message: string) {
    if (mutation.current) return false;
    mutation.current = true;
    listReads.current++;
    setBusy(true);
    try {
      const result = await state.run(async () => ({ value: await action() }), message);
      if (!result || !alive.current) return false;
      apply(result.value);
      return true;
    } finally {
      mutation.current = false;
      if (alive.current) setBusy(false);
    }
  }

  async function createNamedCollection(name: string, tags: string[] = []): Promise<CollectionDto | null> {
    if (!name.trim()) return null;
    let created: CollectionDto | null = null;
    const success = await mutate(() => client.createCollection({ languagePairId: pairId, name: name.trim(), tags }),
      value => {
        created = value;
        setCollections(current => [...current.filter(item => item.id !== value.id), value]);
      }, t("status.collectionCreated"));
    return success ? created : null;
  }

  return {
    ...state, collections, selectedCollectionId, selectedCollection, collectionItems, busy,
    itemsStatus: itemState.status, itemsMessage: itemState.message,
    newCollectionName, newCollectionTags, renameCollectionName,
    setNewCollectionName, setNewCollectionTags, setRenameCollectionName,
    selectCollection, loadCollections, refreshCollectionItems, createNamedCollection,
    forgetMeaning: (id: string) => {
      reads.current++;
      setCollectionItems(current => current.filter(item => item.userMeaningId !== id));
    },
    createCollection: async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      const name = newCollectionName.trim();
      if (!name) return false;
      const created = await createNamedCollection(name,
        [...new Set(newCollectionTags.split(",").map(tag => tag.trim()).filter(Boolean))]);
      if (created) {
        selectCollection(created.id);
        setNewCollectionName(""); setNewCollectionTags("");
      }
      return created !== null;
    },
    renameCollection: async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      const name = renameCollectionName.trim();
      if (!selectedCollection || selectedCollection.isSystem || !name) return false;
      return mutate(() => client.renameCollection(selectedCollection.id, { name }),
        renamed => setCollections(current => current.map(item => item.id === renamed.id ? renamed : item)),
        t("status.collectionRenamed"));
    },
    deleteCollection: async () => {
      if (!selectedCollection || selectedCollection.isSystem) return false;
      const id = selectedCollection.id;
      return mutate(() => client.deleteCollection(id), () => {
        const remaining = collections.filter(item => item.id !== id);
        setCollections(remaining);
        if (selectedRef.current === id) selectCollection((remaining.find(item => item.isSystem) ?? remaining[0])?.id ?? "");
      }, t("status.collectionDeleted"));
    },
    addSavedToCollection: async (collectionId: string, id: string) => {
      if (!collections.some(c => c.id === collectionId)) return false;
      return mutate(() => client.addCollectionItem(collectionId, id), added => {
        if (selectedRef.current === collectionId) {
          reads.current++;
          setCollectionItems(current => [...current.filter(item => item.userMeaningId !== id), added]);
        }
      }, t("status.meaningAddedToCollection"));
    },
    addItemToCollection: async (id: string) => {
      const collectionId = selectedRef.current;
      if (!collectionId || itemState.status === "loading" || collectionItems.some(item => item.userMeaningId === id))
        return false;
      return mutate(() => client.addCollectionItem(collectionId, id), added => {
        if (selectedRef.current === collectionId) {
          reads.current++;
          setCollectionItems(current => [...current.filter(item => item.userMeaningId !== id), added]);
        }
      }, t("status.meaningAddedToCollection"));
    },
    removeSavedFromCollection: async (collectionId: string, id: string) => {
      if (!collections.some(c => c.id === collectionId)) return false;
      return mutate(() => client.removeCollectionItem(collectionId, id), () => {
        if (selectedRef.current === collectionId) {
          reads.current++;
          setCollectionItems(current => current.filter(item => item.userMeaningId !== id));
        }
      }, t("status.meaningRemovedFromCollection"));
    },
    removeItemFromCollection: async (id: string) => {
      const collectionId = selectedRef.current;
      if (!collectionId || itemState.status === "loading") return false;
      return mutate(() => client.removeCollectionItem(collectionId, id), () => {
        if (selectedRef.current === collectionId) {
          reads.current++;
          setCollectionItems(current => current.filter(item => item.userMeaningId !== id));
        }
      }, t("status.meaningRemovedFromCollection"));
    },
  };
}
