import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import type { ApiClient } from "../../../api/client";
import type { SenseTranslationDto, UserMeaningDto } from "../../../api/types";
import { useAsyncStatus } from "../../../shared/useAsyncStatus";

export function useVocabulary(pairId: string, client: ApiClient) {
  const { t } = useTranslation();
  const state = useAsyncStatus();
  const [vocabulary, setVocabulary] = useState<UserMeaningDto[]>([]);
  const pending = useRef(new Set<string>());
  const [pendingIds, setPendingIds] = useState<string[]>([]);
  const alive = useRef(true);
  const reads = useRef(0);
  useEffect(() => { alive.current = true; return () => { alive.current = false; reads.current++; }; }, []);
  const loadVocabulary = useCallback(async () => {
    const ticket = ++reads.current;
    const loaded = await state.run(() => client.getVocabulary(pairId), t("status.loadedVocabulary"));
    if (loaded && alive.current && reads.current === ticket) setVocabulary(loaded);
  }, [client, pairId, state.run, t]);
  useEffect(() => { void loadVocabulary(); }, [loadVocabulary]);

  async function mutate(id: string, action: () => Promise<UserMeaningDto | null>, message: string) {
    if (pending.current.has(id)) return false;
    pending.current.add(id);
    reads.current++;
    setPendingIds([...pending.current]);
    try {
      const result = await state.run(async () => ({ value: await action() }), message);
      if (!result || !alive.current) return false;
      setVocabulary(current => result.value
        ? [...current.filter(item => item.senseTranslationId !== result.value!.senseTranslationId), result.value!]
        : current.filter(item => item.id !== id));
      return true;
    } finally {
      pending.current.delete(id);
      if (alive.current) setPendingIds([...pending.current]);
    }
  }

  return {
    ...state, vocabulary, pendingIds, loadVocabulary,
    saveMeaning: (translation: SenseTranslationDto, collectionId?: string) => mutate(translation.id,
      () => client.saveMeaning({ languagePairId: pairId, senseTranslationId: translation.id, ...(collectionId ? { collectionId } : {}) }),
      t("status.meaningSaved")),
    removeSavedMeaning: (id: string) => mutate(id, async () => {
      await client.removeUserMeaning(id); return null;
    }, t("status.savedMeaningRemoved")),
  };
}
