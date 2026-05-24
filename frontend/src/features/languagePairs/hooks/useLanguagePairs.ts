import { FormEvent, useCallback, useEffect, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { api } from "../../../api/client";
import type { LanguageDto, UserLanguagePairDto } from "../../../api/types";
import type { AsyncRunner } from "../../../shared/useAsyncStatus";

type UseLanguagePairsOptions = {
  run: AsyncRunner;
  setMessage: (message: string) => void;
};

export function useLanguagePairs({ run, setMessage }: UseLanguagePairsOptions) {
  const { t } = useTranslation();
  const [languages, setLanguages] = useState<LanguageDto[]>([]);
  const [languagePairs, setLanguagePairs] = useState<UserLanguagePairDto[]>([]);
  const [selectedPairId, setSelectedPairId] = useState("");
  const [pairSelectorOpen, setPairSelectorOpen] = useState(false);
  const [draftSourceLanguageId, setDraftSourceLanguageId] = useState("");
  const [draftTargetLanguageId, setDraftTargetLanguageId] = useState("");
  const [pairSelectorMessage, setPairSelectorMessage] = useState("");

  const selectedPair = useMemo(
    () => languagePairs.find((pair) => pair.id === selectedPairId) ?? null,
    [languagePairs, selectedPairId],
  );

  const hasDraftSource = Boolean(draftSourceLanguageId);
  const hasDraftTarget = Boolean(draftTargetLanguageId);
  const isSameDraftLanguage =
    hasDraftSource && draftSourceLanguageId === draftTargetLanguageId;
  const isPairSelectorInvalid =
    !hasDraftSource || !hasDraftTarget || isSameDraftLanguage;
  const visiblePairSelectorMessage =
    pairSelectorMessage ||
    (isSameDraftLanguage ? t("languagePair.sameLanguage") : "");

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

  const bootstrap = useCallback(async () => {
    const result = await run(async () => {
      const [loadedLanguages, loadedPairs] = await Promise.all([
        api.getLanguages(),
        api.getLanguagePairs(),
      ]);
      return { loadedLanguages, loadedPairs };
    }, t("status.loadedLanguagesAndPairs"));

    if (!result) return;

    setLanguages(result.loadedLanguages);
    setLanguagePairs(result.loadedPairs);

    if (result.loadedPairs.length > 0) {
      setSelectedPairId(result.loadedPairs[0].id);
    }
  }, [run, t]);

  const changeDraftSourceLanguage = useCallback(
    (languageId: string) => {
      setDraftSourceLanguageId(languageId);
      if (languageId === draftTargetLanguageId) {
        setDraftTargetLanguageId("");
      }
      setPairSelectorMessage("");
    },
    [draftTargetLanguageId],
  );

  const changeDraftTargetLanguage = useCallback((languageId: string) => {
    setDraftTargetLanguageId(languageId);
    setPairSelectorMessage("");
  }, []);

  const confirmNavbarLanguagePair = useCallback(
    async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      setPairSelectorMessage("");

      if (!draftSourceLanguageId || !draftTargetLanguageId) {
        setPairSelectorMessage(t("languagePair.chooseBoth"));
        return;
      }

      if (draftSourceLanguageId === draftTargetLanguageId) {
        setPairSelectorMessage(t("languagePair.sameLanguage"));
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
        setMessage(t("languagePair.selected"));
        return;
      }

      const created = await run(
        () =>
          api.createLanguagePair({
            sourceLanguageId: draftSourceLanguageId,
            targetLanguageId: draftTargetLanguageId,
          }),
        t("languagePair.created"),
      );

      if (!created) return;

      setLanguagePairs((current) =>
        current.some((pair) => pair.id === created.id)
          ? current
          : [...current, created],
      );
      setSelectedPairId(created.id);
      setPairSelectorOpen(false);
    },
    [
      draftSourceLanguageId,
      draftTargetLanguageId,
      languagePairs,
      run,
      setMessage,
      t,
    ],
  );

  return {
    languages,
    languagePairs,
    selectedPair,
    selectedPairId,
    pairSelectorOpen,
    draftSourceLanguageId,
    draftTargetLanguageId,
    visiblePairSelectorMessage,
    isPairSelectorInvalid,
    setPairSelectorOpen,
    bootstrap,
    confirmNavbarLanguagePair,
    changeDraftSourceLanguage,
    changeDraftTargetLanguage,
  };
}
