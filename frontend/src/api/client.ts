import type { LeitnerDeckDto, SubmitLeitnerReviewRequest, LeitnerReviewResultDto } from "./types";
import type { DictionaryDetailsRequest, DictionaryDetailsResult } from "./types";
import type {
  CollectionDto,
  CollectionItemDto,
  CreateCollectionRequest,
  CreateUserLanguagePairRequest,
  DictionaryLookupResultDto,
  DictionaryResolutionRequest,
  DictionaryResolutionResultDto,
  LanguageDto,
  RenameCollectionRequest,
  SaveUserMeaningRequest,
  UserLanguagePairDto,
  UserMeaningDto
} from "./types";
import type { SessionUser } from "./types";
import { apiIdentity, currentIdentityId } from "../features/auth/firebaseClient";
import { createAuthenticatedTransport } from "./transport";

const apiBaseUrl = normalizeBaseUrl(import.meta.env.VITE_API_BASE_URL);
const shouldUseProxy = import.meta.env.DEV;
const authenticatedRequest = createAuthenticatedTransport(apiIdentity, currentIdentityId);

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  return authenticatedRequest<T>(`${shouldUseProxy ? "" : apiBaseUrl}${path}`, init);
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
  getLeitnerDeck: (languagePairId: string, signal?: AbortSignal) =>
    request<LeitnerDeckDto>(`/api/user/review?${query({ languagePairId })}`, { signal }),
  submitLeitnerReview: (id: string, body: SubmitLeitnerReviewRequest, signal?: AbortSignal) =>
    request<LeitnerReviewResultDto>(`/api/user/review/${id}`, { method: "POST", body: JSON.stringify(body), signal }),
  requestDictionaryDetails: (body: DictionaryDetailsRequest, signal?: AbortSignal) =>
    request<DictionaryDetailsResult>("/api/dictionary/details", { method: "POST", body: JSON.stringify(body), signal }),
  readDictionaryDetails: (id: string, signal?: AbortSignal) =>
    request<DictionaryDetailsResult>(`/api/dictionary/details/${id}`, { signal }),
  continueDictionaryCore: (body: { operationId: string; membershipRevision: number; pageNumber: number }, signal?: AbortSignal) =>
    request<DictionaryResolutionResultDto>("/api/dictionary/resolve/continue", { method: "POST", body: JSON.stringify(body), signal }),
  readDictionaryCore: (id: string, signal?: AbortSignal) =>
    request<DictionaryResolutionResultDto>(`/api/dictionary/core/${id}`, { signal }),
  resolveDictionary: (body: DictionaryResolutionRequest) =>
    request<DictionaryResolutionResultDto>("/api/dictionary/resolve", {
      method: "POST",
      body: JSON.stringify(body),
    }),
  synchronizeSession: () => request<SessionUser>("/api/auth/session", { method: "POST" }),
  getLanguages: () => request<LanguageDto[]>("/api/languages"),

  getLanguagePairs: () => request<UserLanguagePairDto[]>("/api/user/language-pairs"),

  setPreferredLanguagePair: (languagePairId: string) =>
    request<UserLanguagePairDto>(`/api/user/language-pairs/${languagePairId}/preferred`, { method: "PUT" }),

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

export type ApiClient = typeof api;
