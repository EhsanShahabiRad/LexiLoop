import { useCallback, useState } from "react";
import { api } from "../../../api/client";
import type { MeaningDto, UserMeaningDto } from "../../../api/types";
import type { AsyncRunner } from "../../../shared/useAsyncStatus";

export function useVocabulary(selectedPairId: string, run: AsyncRunner) {
  const [vocabulary, setVocabulary] = useState<UserMeaningDto[]>([]);

  const clearVocabulary = useCallback(() => {
    setVocabulary([]);
  }, []);

  const loadVocabulary = useCallback(
    async (languagePairId = selectedPairId) => {
      if (!languagePairId) {
        setVocabulary([]);
        return null;
      }

      const loadedVocabulary = await run(
        () => api.getVocabulary(languagePairId),
        "Loaded vocabulary",
      );

      if (loadedVocabulary) setVocabulary(loadedVocabulary);
      return loadedVocabulary;
    },
    [run, selectedPairId],
  );

  const saveMeaning = useCallback(
    async (meaning: MeaningDto) => {
      if (!selectedPairId) return false;

      const saved = await run(
        () =>
          api.saveMeaning({
            languagePairId: selectedPairId,
            meaningId: meaning.id,
          }),
        "Meaning saved",
      );

      if (!saved) return false;

      await loadVocabulary(selectedPairId);
      return true;
    },
    [loadVocabulary, run, selectedPairId],
  );

  const removeSavedMeaning = useCallback(
    async (userMeaningId: string) => {
      if (!selectedPairId) return false;

      const removed = await run(async () => {
        await api.removeUserMeaning(userMeaningId);
        return true;
      },
        "Saved meaning removed",
      );

      if (!removed) return false;

      await loadVocabulary(selectedPairId);
      return true;
    },
    [loadVocabulary, run, selectedPairId],
  );

  return {
    vocabulary,
    clearVocabulary,
    loadVocabulary,
    saveMeaning,
    removeSavedMeaning,
  };
}
