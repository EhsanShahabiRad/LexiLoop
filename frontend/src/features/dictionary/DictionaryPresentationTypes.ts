import type { CollectionDto, CollectionItemDto, SenseTranslationDto, UserMeaningDto } from "../../api/types";
export type DictionaryLearningActions = {
  vocabulary: UserMeaningDto[]; savingIds: string[]; canSave: boolean;
  save: (translation: SenseTranslationDto) => Promise<boolean>;
  collections: CollectionDto[]; collectionItems: CollectionItemDto[]; selectedCollectionId: string;
  collectionsBusy: boolean; canUseCollections: boolean; collectionMessage: string;
  addToCollection: (collectionId: string, userMeaningId: string) => Promise<boolean>;
};
