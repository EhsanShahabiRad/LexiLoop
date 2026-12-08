import { FormEvent, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import type { ApiClient } from "../../../api/client";
import type { LanguageDto, UserLanguagePairDto } from "../../../api/types";
import type { AsyncRunner } from "../../../shared/useAsyncStatus";

type UseLanguagePairsOptions = {
  client: ApiClient;
  run: AsyncRunner;
};

export function useLanguagePairs({ run, client }: UseLanguagePairsOptions) {
  const { t } = useTranslation();
  const [languages, setLanguages] = useState<LanguageDto[]>([]);
  const [languagePairs, setLanguagePairs] = useState<UserLanguagePairDto[]>([]);
  const [selectedPairId, setSelectedPairId] = useState("");
  const [pairSelectorOpen, setPairSelectorOpen] = useState(false);
  const [draftSourceLanguageId, setDraftSourceLanguageId] = useState("");
  const [draftTargetLanguageId, setDraftTargetLanguageId] = useState("");
  const [pairSelectorMessage, setPairSelectorMessage] = useState("");
  const creating = useRef(false);
  const reads = useRef(0);
  useEffect(() => () => { reads.current++; }, []);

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
    (isSameDraftLanguage ? t("languagePair.differentLanguages") : "");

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
    const ticket = ++reads.current;
    const result = await run(async () => {
      const [loadedLanguages, loadedPairs] = await Promise.all([
        client.getLanguages(),
        client.getLanguagePairs(),
      ]);
      return { loadedLanguages, loadedPairs };
    }, t("status.loadedLanguagesAndPairs"));

    if (!result || reads.current !== ticket) return;

    setLanguages(result.loadedLanguages);
    setLanguagePairs(result.loadedPairs);

    const preferredPair = result.loadedPairs.find(pair => pair.isPreferred);
    setSelectedPairId(current => result.loadedPairs.some(pair => pair.id === current)
      ? current : preferredPair?.id ?? result.loadedPairs[0]?.id ?? "");
  }, [client, run, t]);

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
        setPairSelectorMessage(t("languagePair.chooseLearningAndReference"));
        return;
      }

      if (draftSourceLanguageId === draftTargetLanguageId) {
        setPairSelectorMessage(t("languagePair.differentLanguages"));
        return;
      }

      const existingPair = languagePairs.find(
        (pair) =>
          pair.sourceLanguage.id === draftSourceLanguageId &&
          pair.targetLanguage.id === draftTargetLanguageId,
      );

      if (creating.current) return;
      creating.current = true;
      reads.current++;
      try {
      if (existingPair) {
        const selected = await run(() => client.setPreferredLanguagePair(existingPair.id), t("languagePair.selected"));
        if (!selected) return;
        setLanguagePairs(current => current.map(pair => ({ ...pair, isPreferred: pair.id === selected.id })));
        setSelectedPairId(selected.id);
        setPairSelectorOpen(false);
        return;
      }

      const created = await run(
        () =>
          client.createLanguagePair({
            sourceLanguageId: draftSourceLanguageId,
            targetLanguageId: draftTargetLanguageId,
          }),
        t("languagePair.created"),
      );

      if (!created) return;

      setLanguagePairs((current) =>
        current.some((pair) => pair.id === created.id)
          ? current.map(pair => ({ ...pair, isPreferred: pair.id === created.id }))
          : [...current.map(pair => ({ ...pair, isPreferred: false })), created],
      );
      setSelectedPairId(created.id);
      setPairSelectorOpen(false);
      } finally { creating.current = false; }
    },
    [
      draftSourceLanguageId,
      client,
      draftTargetLanguageId,
      languagePairs,
      run,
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
