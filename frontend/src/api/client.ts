import type {
  CollectionDto,
  CollectionItemDto,
  CreateCollectionRequest,
  CreateUserLanguagePairRequest,
  DictionaryLookupResultDto,
  LanguageDto,
  RenameCollectionRequest,
  SaveUserMeaningRequest,
  UserLanguagePairDto,
  UserMeaningDto
} from "./types";

const apiBaseUrl = normalizeBaseUrl(import.meta.env.VITE_API_BASE_URL);
const shouldUseProxy = import.meta.env.DEV;

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(`${shouldUseProxy ? "" : apiBaseUrl}${path}`, {
    ...init,
    headers: {
      "Content-Type": "application/json",
      ...init?.headers
    }
  });

  if (!response.ok) {
    const message = await readError(response);
    throw new Error(message);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

async function readError(response: Response): Promise<string> {
  const fallback = `${response.status} ${response.statusText}`;

  try {
    const payload = (await response.json()) as { error?: string; title?: string };
    return payload.error || payload.title || fallback;
  } catch {
    return fallback;
  }
}

function normalizeBaseUrl(value: string | undefined): string {
  return (value || "https://localhost:7049").replace(/\/+$/, "");
}

function query(params: Record<string, string | undefined>): string {
  const queryParams = new URLSearchParams();

  Object.entries(params).forEach(([key, value]) => {
    if (value) queryParams.set(key, value);
  });

  return queryParams.toString();
}

export const api = {
  getLanguages: () => request<LanguageDto[]>("/api/languages"),

  getLanguagePairs: () => request<UserLanguagePairDto[]>("/api/user/language-pairs"),

  createLanguagePair: (body: CreateUserLanguagePairRequest) =>
    request<UserLanguagePairDto>("/api/user/language-pairs", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  lookupDictionary: (
    sourceLanguage: string,
    targetLanguage: string,
    text: string,
    languagePairId?: string,
  ) =>
    request<DictionaryLookupResultDto>(
      `/api/dictionary/lookup?${query({
        sourceLanguage,
        targetLanguage,
        text,
        languagePairId,
      })}`
    ),

  saveMeaning: (body: SaveUserMeaningRequest) =>
    request<UserMeaningDto>("/api/user/vocabulary", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  getVocabulary: (languagePairId: string) =>
    request<UserMeaningDto[]>(`/api/user/vocabulary?${query({ languagePairId })}`),

  removeUserMeaning: (userMeaningId: string) =>
    request<void>(`/api/user/vocabulary/${userMeaningId}`, {
      method: "DELETE"
    }),

  getCollections: (languagePairId: string) =>
    request<CollectionDto[]>(`/api/collections?${query({ languagePairId })}`),

  createCollection: (body: CreateCollectionRequest) =>
    request<CollectionDto>("/api/collections", {
      method: "POST",
      body: JSON.stringify(body)
    }),

  renameCollection: (collectionId: string, body: RenameCollectionRequest) =>
    request<CollectionDto>(`/api/collections/${collectionId}`, {
      method: "PATCH",
      body: JSON.stringify(body)
    }),

  deleteCollection: (collectionId: string) =>
    request<void>(`/api/collections/${collectionId}`, {
      method: "DELETE"
    }),

  getCollectionItems: (collectionId: string) =>
    request<CollectionItemDto[]>(`/api/collections/${collectionId}/items`),

  addCollectionItem: (collectionId: string, userMeaningId: string) =>
    request<CollectionItemDto>(`/api/collections/${collectionId}/items/${userMeaningId}`, {
      method: "POST"
    }),

  removeCollectionItem: (collectionId: string, userMeaningId: string) =>
    request<void>(`/api/collections/${collectionId}/items/${userMeaningId}`, {
      method: "DELETE"
    })
};
