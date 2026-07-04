import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { api } from "../../../api/client";
import type { SenseTranslationDto, UserMeaningDto } from "../../../api/types";
import type { AsyncRunner } from "../../../shared/useAsyncStatus";

export function useVocabulary(selectedPairId: string, run: AsyncRunner) {
  const { t } = useTranslation();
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
        t("status.loadedVocabulary"),
      );

      if (loadedVocabulary) setVocabulary(loadedVocabulary);
      return loadedVocabulary;
    },
    [run, selectedPairId, t],
  );

  const saveMeaning = useCallback(
    async (translation: SenseTranslationDto) => {
      if (!selectedPairId) return false;

      const saved = await run(
        () =>
          api.saveMeaning({
            languagePairId: selectedPairId,
            senseTranslationId: translation.id,
          }),
        t("status.meaningSaved"),
      );

      if (!saved) return false;

      await loadVocabulary(selectedPairId);
      return true;
    },
    [loadVocabulary, run, selectedPairId, t],
  );

  const removeSavedMeaning = useCallback(
    async (userMeaningId: string) => {
      if (!selectedPairId) return false;

      const removed = await run(async () => {
        await api.removeUserMeaning(userMeaningId);
        return true;
      },
        t("status.savedMeaningRemoved"),
      );

      if (!removed) return false;

      await loadVocabulary(selectedPairId);
      return true;
    },
    [loadVocabulary, run, selectedPairId, t],
  );

  return {
    vocabulary,
    clearVocabulary,
    loadVocabulary,
    saveMeaning,
    removeSavedMeaning,
  };
}
