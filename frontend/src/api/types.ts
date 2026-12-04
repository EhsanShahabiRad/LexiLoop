export type SessionUser = {
  id: string;
  email: string;
  displayName: string | null;
  photoUrl: string | null;
  isEmailVerified: boolean;
  role: string;
};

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
  queryText: string;
  sourceLanguage: string;
  targetLanguage: string;
  isCached: boolean;
  found: boolean;
  matches: DictionaryLexemeMatchDto[];
};

export type DictionaryResolutionRequest = {
  text: string;
  queryLanguage: string;
  learningLanguage: string;
  referenceLanguage: string;
};

export type DictionaryResolutionResultDto = {
  queryText: string;
  queryLanguage: string;
  learningLanguage: string;
  referenceLanguage: string;
  status: string;
  matches: DictionaryLexemeMatchDto[];
};

export type DictionaryWordDto = {
  id: string;
  text: string;
  normalizedText: string;
  languageCode: string;
};

export type DictionaryLexemeMatchDto = {
  matchType: string;
  matchedText: string;
  matchedFormIds: string[];
  word: DictionaryWordDto;
  lexeme: {
    id: string;
    partOfSpeechId: string | null;
    partOfSpeechCode: string | null;
    partOfSpeechName: string | null;
    entryKind: string;
    lexemeKey: string | null;
    displayOrder: number;
    senses: WordSenseDto[];
    forms: WordFormDto[];
    grammarProfiles: GrammarProfileDto[];
    pronunciations: PronunciationDto[];
    examples: ExampleSentenceDto[];
    lexicalRelations?: {
      id: string;
      wordSenseId: string | null;
      relationType: string;
      targetText: string;
      targetLanguage: string;
      targetWordId: string | null;
      targetWordLexemeId: string | null;
      targetSenseId: string | null;
      resolutionStatus: string;
    }[];
    componentStates?: {
      componentType: string;
      wordSenseId: string | null;
      referenceLanguage: string | null;
      coverageStatus: string;
      reviewStatus: string;
      isStale: boolean;
    }[];
    coverageStatus?: string | null;
  };
};

export type WordSenseDto = {
  id: string;
  definitionText: string | null;
  usageNote: string | null;
  registerLabel: string | null;
  domainLabel: string | null;
  displayOrder: number;
  translations: SenseTranslationDto[];
  examples: ExampleSentenceDto[];
};

export type SenseTranslationDto = {
  id: string;
  targetLanguageCode: string;
  translationText: string;
  normalizedTranslationText: string;
  usageNote: string | null;
  registerLabel: string | null;
  displayOrder: number;
  isSaved: boolean;
};

export type WordFormDto = {
  id: string;
  formType: string;
  formText: string;
  normalizedFormText: string;
  tense: string | null;
  mood: string | null;
  grammaticalPerson: string | null;
  grammaticalNumber: string | null;
  grammaticalGender: string | null;
  grammaticalCase: string | null;
  degree: string | null;
  grammarNote: string | null;
  featuresJson: string | null;
  displayOrder: number;
};

export type ExampleSentenceDto = {
  id: string;
  senseId: string | null;
  senseTranslationId: string | null;
  sourceSentence: string;
  normalizedSourceSentence: string;
  translatedSentence: string | null;
  normalizedTranslatedSentence: string | null;
  difficultyLevel: string | null;
  note: string | null;
  displayOrder: number;
};

export type GrammarProfileDto = {
  id: string;
  profileType: string;
  coverageStatus: string | null;
  article: string | null;
  grammaticalGender: string | null;
  primaryAuxiliaryVerb: string | null;
  isIrregular: boolean | null;
  isReflexive: boolean | null;
  isSeparable: boolean | null;
  transitivity: string | null;
  conjugationClass: string | null;
  notes: string | null;
  featuresJson: string | null;
};

export type PronunciationDto = {
  id: string;
  wordFormId: string | null;
  text: string;
  normalizedText: string;
  ipa: string | null;
  accent: string | null;
  region: string | null;
  audioUrl: string | null;
  audioFormat: string | null;
  featuresJson: string | null;
};

export type SaveUserMeaningRequest = {
  languagePairId: string;
  senseTranslationId: string;
};

export type LearningStatusValue = string | number;
export type CollectionKindValue = string | number;

export type UserMeaningDto = {
  id: string;
  languagePairId: string;
  senseTranslationId: string;
  senseId: string;
  wordId: string;
  wordText: string;
  normalizedWordText: string;
  translationText: string;
  normalizedTranslationText: string;
  sourceLanguageCode: string;
  targetLanguageCode: string;
  partOfSpeechId: string | null;
  partOfSpeechCode: string | null;
  partOfSpeechName: string | null;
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
  senseTranslationId: string;
  senseId: string;
  wordId: string;
  wordText: string;
  normalizedWordText: string;
  translationText: string;
  normalizedTranslationText: string;
  learningStatus: LearningStatusValue;
  addedAtUtc: string;
};
