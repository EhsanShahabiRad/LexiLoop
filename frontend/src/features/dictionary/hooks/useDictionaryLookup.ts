import { FormEvent, useCallback, useState } from "react";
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
        "Dictionary lookup completed",
      );

      if (result) setLookupResult(result);
    },
    [lookupText, run, selectedPair],
  );

  return {
    lookupText,
    lookupResult,
    setLookupText,
    resetLookupResult,
    lookupDictionary,
  };
}
