import { FormEvent, useCallback, useMemo, useState } from "react";
import { api } from "../../../api/client";
import type { CollectionDto, CollectionItemDto } from "../../../api/types";
import type { AsyncRunner } from "../../../shared/useAsyncStatus";

export function useCollections(selectedPairId: string, run: AsyncRunner) {
  const [collections, setCollections] = useState<CollectionDto[]>([]);
  const [selectedCollectionId, setSelectedCollectionId] = useState("");
  const [collectionItems, setCollectionItems] = useState<CollectionItemDto[]>(
    [],
  );
  const [newCollectionName, setNewCollectionName] = useState("Travel");
  const [newCollectionTags, setNewCollectionTags] = useState("A1, test");
  const [renameCollectionName, setRenameCollectionName] = useState("");

  const selectedCollection = useMemo(
    () =>
      collections.find(
        (collection) => collection.id === selectedCollectionId,
      ) ?? null,
    [collections, selectedCollectionId],
  );

  const resetPairScopedCollectionState = useCallback(() => {
    setSelectedCollectionId("");
    setCollectionItems([]);
    setRenameCollectionName("");
  }, []);

  const loadCollections = useCallback(
    async (languagePairId = selectedPairId) => {
      if (!languagePairId) {
        setCollections([]);
        resetPairScopedCollectionState();
        return null;
      }

      const loadedCollections = await run(
        () => api.getCollections(languagePairId),
        "Loaded collections",
      );

      if (!loadedCollections) return null;

      setCollections(loadedCollections);
      setSelectedCollectionId((current) => {
        const nextCollection =
          loadedCollections.find((collection) => collection.id === current) ??
          loadedCollections[0] ??
          null;

        setRenameCollectionName(nextCollection?.name ?? "");
        return nextCollection?.id ?? "";
      });

      return loadedCollections;
    },
    [resetPairScopedCollectionState, run, selectedPairId],
  );

  const refreshCollectionItems = useCallback(
    async (collectionId = selectedCollectionId) => {
      if (!collectionId) {
        setCollectionItems([]);
        return null;
      }

      const items = await run(
        () => api.getCollectionItems(collectionId),
        "Collection items refreshed",
      );

      if (items) setCollectionItems(items);
      return items;
    },
    [run, selectedCollectionId],
  );

  const selectCollection = useCallback((collection: CollectionDto) => {
    setSelectedCollectionId(collection.id);
    setRenameCollectionName(collection.name);
  }, []);

  const createCollection = useCallback(
    async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      if (!selectedPairId) return null;

      const created = await run(
        () =>
          api.createCollection({
            languagePairId: selectedPairId,
            name: newCollectionName,
            tags: splitTags(newCollectionTags),
          }),
        "Collection created",
      );

      if (!created) return null;

      setSelectedCollectionId(created.id);
      setRenameCollectionName(created.name);
      await loadCollections(selectedPairId);
      return created;
    },
    [
      loadCollections,
      newCollectionName,
      newCollectionTags,
      run,
      selectedPairId,
    ],
  );

  const renameCollection = useCallback(
    async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      if (!selectedCollectionId) return null;

      const renamed = await run(
        () =>
          api.renameCollection(selectedCollectionId, {
            name: renameCollectionName,
          }),
        "Collection renamed",
      );

      if (!renamed) return null;

      if (selectedPairId) await loadCollections(selectedPairId);
      return renamed;
    },
    [
      loadCollections,
      renameCollectionName,
      run,
      selectedCollectionId,
      selectedPairId,
    ],
  );

  const deleteCollection = useCallback(
    async (collectionId: string) => {
      if (!selectedPairId) return false;

      const deleted = await run(async () => {
        await api.deleteCollection(collectionId);
        return true;
      }, "Collection deleted");

      if (!deleted) return false;

      await loadCollections(selectedPairId);
      return true;
    },
    [loadCollections, run, selectedPairId],
  );

  const addItemToCollection = useCallback(
    async (userMeaningId: string) => {
      if (!selectedCollectionId) return false;

      const added = await run(
        () => api.addCollectionItem(selectedCollectionId, userMeaningId),
        "Saved meaning added to collection",
      );

      if (!added) return false;

      await refreshCollectionItems(selectedCollectionId);
      return true;
    },
    [refreshCollectionItems, run, selectedCollectionId],
  );

  const removeItemFromCollection = useCallback(
    async (userMeaningId: string) => {
      if (!selectedCollectionId) return false;

      const removed = await run(async () => {
        await api.removeCollectionItem(selectedCollectionId, userMeaningId);
        return true;
      }, "Saved meaning removed from collection");

      if (!removed) return false;

      await refreshCollectionItems(selectedCollectionId);
      return true;
    },
    [refreshCollectionItems, run, selectedCollectionId],
  );

  return {
    collections,
    selectedCollection,
    selectedCollectionId,
    collectionItems,
    newCollectionName,
    newCollectionTags,
    renameCollectionName,
    setNewCollectionName,
    setNewCollectionTags,
    setRenameCollectionName,
    resetPairScopedCollectionState,
    loadCollections,
    refreshCollectionItems,
    selectCollection,
    createCollection,
    renameCollection,
    deleteCollection,
    addItemToCollection,
    removeItemFromCollection,
  };
}

function splitTags(value: string): string[] {
  return value
    .split(",")
    .map((tag) => tag.trim())
    .filter(Boolean);
}
