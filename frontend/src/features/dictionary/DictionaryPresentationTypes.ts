import type { CollectionDto, CollectionItemDto, SenseTranslationDto, UserMeaningDto } from "../../api/types";
export type DictionaryLearningActions = {
  vocabulary: UserMeaningDto[]; savingIds: string[]; canSave: boolean;
  save: (translation: SenseTranslationDto, collectionId?: string) => Promise<boolean>;
  collections: CollectionDto[]; collectionsBusy: boolean;
  collectionsStatus: "idle" | "loading" | "ready" | "error"; collectionMessage: string;
  createCollection: (name: string) => Promise<CollectionDto | null>;
  reloadCollections: () => Promise<void>;
  readCollectionItems: (collectionId: string) => Promise<CollectionItemDto[]>;
  removeFromCollection: (collectionId: string, userMeaningId: string) => Promise<boolean>;
};
