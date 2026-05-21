export type LanguageDto = {
  id: string;
  code: string;
  name: string;
  nativeName: string | null;
  sortOrder: number;
};

export type UserLanguagePairDto = {
  id: string;
  sourceLanguage: LanguageDto;
  targetLanguage: LanguageDto;
  createdAtUtc: string;
};

export type CreateUserLanguagePairRequest = {
  sourceLanguageId: string;
  targetLanguageId: string;
};

export type DictionaryLookupResultDto = {
  wordId: string;
  text: string;
  normalizedText: string;
  sourceLanguage: string;
  targetLanguage: string;
  isCached: boolean;
  meanings: MeaningDto[];
  wordForms: WordFormDto[];
  grammarProfile: GrammarProfileDto | null;
};

export type MeaningDto = {
  id: string;
  meaningText: string;
  normalizedMeaning: string;
  partOfSpeechId: string;
  partOfSpeechCode: string;
  partOfSpeechName: string;
  usageNote: string | null;
  sourceProvider: string | null;
  providerReference: string | null;
  exampleSentences: ExampleSentenceDto[];
};

export type WordFormDto = {
  id: string;
  formType: string;
  formText: string;
  normalizedForm: string;
  partOfSpeechId: string | null;
  tense: string | null;
  mood: string | null;
  grammaticalPerson: string | null;
  grammaticalNumber: string | null;
  grammaticalCase: string | null;
  gender: string | null;
  note: string | null;
  sortOrder: number;
};

export type ExampleSentenceDto = {
  id: string;
  sourceSentence: string;
  translatedSentence: string;
  difficultyLevel: string | null;
  note: string | null;
  sourceProvider: string | null;
  providerReference: string | null;
  sortOrder: number;
};

export type GrammarProfileDto = {
  id: string;
  partOfSpeechId: string | null;
  article: string | null;
  gender: string | null;
  pluralForm: string | null;
  auxiliaryVerb: string | null;
  comparativeForm: string | null;
  superlativeForm: string | null;
  isIrregular: boolean;
  grammarNote: string | null;
};

export type SaveUserMeaningRequest = {
  languagePairId: string;
  meaningId: string;
};

export type LearningStatusValue = string | number;
export type CollectionKindValue = string | number;

export type UserMeaningDto = {
  id: string;
  languagePairId: string;
  meaningId: string;
  wordId: string;
  wordText: string;
  normalizedWordText: string;
  meaningText: string;
  normalizedMeaning: string;
  sourceLanguageCode: string;
  targetLanguageCode: string;
  partOfSpeechId: string;
  partOfSpeechCode: string;
  partOfSpeechName: string;
  learningStatus: LearningStatusValue;
  reviewCount: number;
  correctCount: number;
  incorrectCount: number;
  lastReviewedAtUtc: string | null;
  nextReviewAtUtc: string | null;
  addedAtUtc: string;
  updatedAtUtc: string;
};

export type CollectionDto = {
  id: string;
  languagePairId: string;
  name: string;
  kind: CollectionKindValue;
  color: string | null;
  isSystem: boolean;
  tags: string[];
  createdAtUtc: string;
  updatedAtUtc: string;
};

export type CreateCollectionRequest = {
  languagePairId: string;
  name: string;
  color?: string | null;
  tags?: string[];
};

export type RenameCollectionRequest = {
  name: string;
};

export type CollectionItemDto = {
  id: string;
  collectionId: string;
  userMeaningId: string;
  meaningId: string;
  wordId: string;
  wordText: string;
  normalizedWordText: string;
  meaningText: string;
  normalizedMeaning: string;
  learningStatus: LearningStatusValue;
  addedAtUtc: string;
};
