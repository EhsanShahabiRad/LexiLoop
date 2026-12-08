import { useDictionaryDetails } from "./useDictionaryDetails";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { ApiClient } from "../../../api/client";
import { ApiError } from "../../../api/transport";
import type { DictionaryResolutionResultDto, UserLanguagePairDto } from "../../../api/types";
import { useAsyncStatus } from "../../../shared/useAsyncStatus";
import { normalizeSearchText, readRecentSearches, recentStorageKey, sameSearch,
  type RecentDictionarySearch } from "../recentSearches";

export function useDictionaryLookup(pair: UserLanguagePairDto, userId: string, client: ApiClient) {
  const { t } = useTranslation();
  const state = useAsyncStatus();
  const [lookupText, setLookupText] = useState("");
  const [queryLanguage, setQueryLanguage] = useState(pair.sourceLanguage.code);
  const [lookupResult, setLookupResult] = useState<DictionaryResolutionResultDto | null>(null);
  const [hasLookupAttempted, setHasLookupAttempted] = useState(false);
  const [history, setHistory] = useState(() => readRecentSearches(localStorage, userId));
  const [historyUnavailable, setHistoryUnavailable] = useState(false);
  const sequence = useRef(0);
  const details = useDictionaryDetails(client, sequence, setLookupResult);
  const viewId = useRef(crypto.randomUUID());
  const snapshot = useRef<DictionaryResolutionResultDto | null>(null);
  if (hasLookupAttempted && lookupResult) snapshot.current = lookupResult;
  const onPop = useRef(() => {});
  function showHome() {
    sequence.current++; details.resetDetails();
    setLookupResult(null); setHasLookupAttempted(false); setLookupText("");
  }
  onPop.current = () => {
    if (window.history.state?.lexiloopDictionaryView === viewId.current && snapshot.current) {
      setLookupResult(snapshot.current); setLookupText(snapshot.current.queryText);
      setQueryLanguage(snapshot.current.queryLanguage); setHasLookupAttempted(true);
    } else showHome();
  };
  useEffect(() => {
    const pop = () => onPop.current();
    window.addEventListener("popstate", pop);
    return () => { sequence.current++; window.removeEventListener("popstate", pop); };
  }, []);
  function backToHome() {
    if (window.history.state?.lexiloopDictionaryView === viewId.current) window.history.back();
    else showHome();
  }

  function updateHistory(next: RecentDictionarySearch[]) {
    setHistory(next);
    try {
      localStorage.setItem(recentStorageKey(userId), JSON.stringify(next));
      setHistoryUnavailable(false);
    } catch { setHistoryUnavailable(true); }
  }

  async function search(text = lookupText, language = queryLanguage) {
    const normalized = normalizeSearchText(text);
    const invalid = !normalized || normalized.length > 256 || /[\u0000-\u001f\u007f-\u009f]/u.test(normalized);
    if (window.history.state?.lexiloopDictionaryView !== viewId.current)
      window.history.pushState({ ...window.history.state, lexiloopDictionaryView: viewId.current }, "");
    snapshot.current = null;
    const ticket = ++sequence.current;
    details.resetDetails();
    setLookupText(normalized);
    setQueryLanguage(language);
    setHasLookupAttempted(true);
    setLookupResult(null);
    const result = await state.run(async () => {
      if (invalid) throw new Error(t("workspace.invalidSearch"));
      try {
        const response = await client.resolveDictionary({
      text: normalized, queryLanguage: language,
      learningLanguage: pair.sourceLanguage.code, referenceLanguage: pair.targetLanguage.code,
      });
        if (response.status === "invalid_input") throw new Error(t("workspace.invalidSearch"));
        if (response.status === "unavailable" || response.status === "resolved" && response.matches.length === 0)
          throw new Error(t("workspace.searchUnavailable"));
        return response;
      } catch (error) {
        if (error instanceof ApiError && error.status === 503) throw new Error(t("workspace.searchUnavailable"));
        if (error instanceof ApiError && error.status === 400) throw new Error(t("workspace.invalidSearch"));
        throw error;
      }
    }, t("status.lookupCompleted"));
    if (!result || ticket !== sequence.current) return;
    setLookupResult(result);
    if (result.status !== "invalid_input" && result.status !== "unavailable") {
      const recent: RecentDictionarySearch = { text: normalized, queryLanguage: language,
        sourceLanguageCode: pair.sourceLanguage.code, targetLanguageCode: pair.targetLanguage.code,
        searchedAtUtc: new Date().toISOString() };
      // Read storage again so histories from other pairs are retained after workspace remounts.
      const current = readRecentSearches(localStorage, userId);
      updateHistory([recent, ...current.filter(item => !sameSearch(item, recent))].slice(0, 30));
    }
  }

  return {
    ...state, ...details, lookupText, setLookupText, queryLanguage, setQueryLanguage, lookupResult,
    hasLookupAttempted, historyUnavailable, backToHome,
    recentSearches: history.filter(item => item.sourceLanguageCode === pair.sourceLanguage.code
      && item.targetLanguageCode === pair.targetLanguage.code),
    searchWord: (text: string, language: string) => search(text, language),
    lookupDictionary: (event: FormEvent<HTMLFormElement>) => { event.preventDefault(); return search(); },
    lookupRecentSearch: (item: RecentDictionarySearch) => search(item.text, item.queryLanguage),
    removeRecentSearch: (item: RecentDictionarySearch) => updateHistory(history.filter(other => !sameSearch(other, item))),
    clearRecentSearches: () => updateHistory(history.filter(item =>
      item.sourceLanguageCode !== pair.sourceLanguage.code || item.targetLanguageCode !== pair.targetLanguage.code)),
  };
}
