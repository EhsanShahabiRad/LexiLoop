export type RecentDictionarySearch = {
  text: string;
  queryLanguage: string;
  sourceLanguageCode: string;
  targetLanguageCode: string;
  searchedAtUtc: string;
};

export const recentStorageKey = (userId: string) => `lexiloop.dictionary.recentSearches:${userId}`;
export const normalizeSearchText = (text: string) => text.trim().normalize("NFC");

export function readRecentSearches(storage: Pick<Storage, "getItem">, userId: string): RecentDictionarySearch[] {
  try {
    const data: unknown = JSON.parse(storage.getItem(recentStorageKey(userId)) ?? "[]");
    if (!Array.isArray(data)) return [];
    const searches: RecentDictionarySearch[] = [];
    for (const raw of data) {
      if (!raw || typeof raw !== "object") continue;
      const item = raw as Record<string, unknown>;
      // Existing user-scoped history used searchedAt and had no queryLanguage.
      const searchedAtUtc = item.searchedAtUtc ?? item.searchedAt;
      const queryLanguage = item.queryLanguage ?? item.sourceLanguageCode;
      if (typeof item.text !== "string" || !item.text.trim() || item.text.length > 256
        || typeof item.sourceLanguageCode !== "string" || !item.sourceLanguageCode
        || typeof item.targetLanguageCode !== "string" || !item.targetLanguageCode
        || typeof searchedAtUtc !== "string" || !Number.isFinite(Date.parse(searchedAtUtc))
        || (queryLanguage !== item.sourceLanguageCode && queryLanguage !== item.targetLanguageCode)) continue;
      const search: RecentDictionarySearch = {
        text: normalizeSearchText(item.text), queryLanguage: queryLanguage as string,
        sourceLanguageCode: item.sourceLanguageCode, targetLanguageCode: item.targetLanguageCode, searchedAtUtc,
      };
      if (!searches.some(other => sameSearch(other, search))) searches.push(search);
      if (searches.length === 30) break;
    }
    return searches;
  } catch { return []; }
}

export function sameSearch(a: RecentDictionarySearch, b: RecentDictionarySearch) {
  return a.text === b.text && a.queryLanguage === b.queryLanguage
    && a.sourceLanguageCode === b.sourceLanguageCode && a.targetLanguageCode === b.targetLanguageCode;
}
