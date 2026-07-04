import { type FormEvent, useCallback, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { api } from "../../../api/client";
import type {
  DictionaryLookupResultDto,
  UserLanguagePairDto,
} from "../../../api/types";
import type { AsyncRunner } from "../../../shared/useAsyncStatus";

export type RecentDictionarySearch = {
  text: string;
  sourceLanguageCode: string;
  targetLanguageCode: string;
  searchedAt: string;
};

const recentSearchesStorageKey = "lexiloop.dictionary.recentSearches";
const maxRecentSearches = 30;

export function useDictionaryLookup(
  selectedPair: UserLanguagePairDto | null,
  run: AsyncRunner,
) {
  const { t } = useTranslation();
  const [lookupText, setLookupText] = useState("");
  const [lookupResult, setLookupResult] =
    useState<DictionaryLookupResultDto | null>(null);
  const [hasLookupAttempted, setHasLookupAttempted] = useState(false);
  const [recentSearches, setRecentSearches] = useState<RecentDictionarySearch[]>(
    readRecentSearches,
  );

  const pairRecentSearches = useMemo(
    () =>
      selectedPair
        ? recentSearches.filter(
            (search) =>
              search.sourceLanguageCode === selectedPair.sourceLanguage.code &&
              search.targetLanguageCode === selectedPair.targetLanguage.code,
          )
        : [],
    [recentSearches, selectedPair],
  );

  const resetLookupResult = useCallback(() => {
    setLookupResult(null);
    setLookupText("");
    setHasLookupAttempted(false);
  }, []);

  const runLookup = useCallback(
    async (text: string) => {
      const normalizedText = normalizeSearchText(text);
      if (!selectedPair || !normalizedText) return;

      setLookupText(normalizedText);
      setHasLookupAttempted(true);
      setRecentSearches((current) => {
        const nextSearch: RecentDictionarySearch = {
          text: normalizedText,
          sourceLanguageCode: selectedPair.sourceLanguage.code,
          targetLanguageCode: selectedPair.targetLanguage.code,
          searchedAt: new Date().toISOString(),
        };
        const updated = [
          nextSearch,
          ...current.filter(
            (search) => !isMatchingRecentSearch(search, nextSearch),
          ),
        ].slice(0, maxRecentSearches);

        persistRecentSearches(updated);
        return updated;
      });

      const result = await run(
        () =>
          api.lookupDictionary(
            selectedPair.sourceLanguage.code,
            selectedPair.targetLanguage.code,
            normalizedText,
            selectedPair.id,
          ),
        t("status.lookupCompleted"),
      );

      if (result) setLookupResult(result);
    },
    [run, selectedPair, t],
  );

  const lookupDictionary = useCallback(
    async (event: FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      await runLookup(lookupText);
    },
    [lookupText, runLookup],
  );

  const lookupRecentSearch = useCallback(
    async (text: string) => {
      await runLookup(text);
    },
    [runLookup],
  );

  return {
    lookupText,
    lookupResult,
    hasLookupAttempted,
    recentSearches: pairRecentSearches,
    setLookupText,
    resetLookupResult,
    lookupDictionary,
    lookupRecentSearch,
  };
}

function readRecentSearches(): RecentDictionarySearch[] {
  try {
    const storedValue = localStorage.getItem(recentSearchesStorageKey);
    if (!storedValue) return [];

    const parsed: unknown = JSON.parse(storedValue);
    if (!Array.isArray(parsed)) return [];

    return normalizeStoredRecentSearches(
      parsed.filter(isRecentDictionarySearch),
    ).slice(0, maxRecentSearches);
  } catch {
    return [];
  }
}

function persistRecentSearches(searches: RecentDictionarySearch[]) {
  try {
    localStorage.setItem(recentSearchesStorageKey, JSON.stringify(searches));
  } catch {
    // Local storage can be unavailable in restricted browsing contexts.
  }
}

function isRecentDictionarySearch(value: unknown): value is RecentDictionarySearch {
  if (!value || typeof value !== "object") return false;

  const search = value as Record<string, unknown>;
  return (
    typeof search.text === "string" &&
    typeof search.sourceLanguageCode === "string" &&
    typeof search.targetLanguageCode === "string" &&
    typeof search.searchedAt === "string"
  );
}

function normalizeSearchText(text: string): string {
  const normalizedText = text.trim().toLocaleLowerCase();
  if (!normalizedText) return "";

  return normalizedText.charAt(0).toLocaleUpperCase() + normalizedText.slice(1);
}

function normalizeStoredRecentSearches(
  searches: RecentDictionarySearch[],
): RecentDictionarySearch[] {
  return searches.reduce<RecentDictionarySearch[]>((normalizedSearches, search) => {
    const normalizedText = normalizeSearchText(search.text);
    if (!normalizedText) return normalizedSearches;

    const normalizedSearch = { ...search, text: normalizedText };
    if (
      normalizedSearches.some((existingSearch) =>
        isMatchingRecentSearch(existingSearch, normalizedSearch),
      )
    ) {
      return normalizedSearches;
    }

    normalizedSearches.push(normalizedSearch);
    return normalizedSearches;
  }, []);
}

function isMatchingRecentSearch(
  search: RecentDictionarySearch,
  nextSearch: RecentDictionarySearch,
): boolean {
  return (
    search.sourceLanguageCode === nextSearch.sourceLanguageCode &&
    search.targetLanguageCode === nextSearch.targetLanguageCode &&
    normalizeSearchText(search.text) === nextSearch.text
  );
}
