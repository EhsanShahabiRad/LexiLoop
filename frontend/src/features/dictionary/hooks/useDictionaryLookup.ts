import { FormEvent, useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { api } from "../../../api/client";
import type {
  DictionaryLookupResultDto,
  UserLanguagePairDto,
} from "../../../api/types";
import type { AsyncRunner } from "../../../shared/useAsyncStatus";

export function useDictionaryLookup(
  selectedPair: UserLanguagePairDto | null,
  run: AsyncRunner,
) {
  const { t } = useTranslation();
  const [lookupText, setLookupText] = useState("house");
  const [lookupResult, setLookupResult] =
    useState<DictionaryLookupResultDto | null>(null);

  const resetLookupResult = useCallback(() => {
    setLookupResult(null);
  }, []);

  const lookupDictionary = useCallback(
    async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      if (!selectedPair) return;

      const result = await run(
        () =>
          api.lookupDictionary(
            selectedPair.sourceLanguage.code,
            selectedPair.targetLanguage.code,
            lookupText,
          ),
        t("status.lookupCompleted"),
      );

      if (result) setLookupResult(result);
    },
    [lookupText, run, selectedPair, t],
  );

  return {
    lookupText,
    lookupResult,
    setLookupText,
    resetLookupResult,
    lookupDictionary,
  };
}
