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
  word: DictionaryWordDto | null;
  sourceLanguage: string;
  targetLanguage: string;
  isCached: boolean;
  found: boolean;
  senses: WordSenseDto[];
};

export type DictionaryWordDto = {
  id: string;
  text: string;
  normalizedText: string;
  languageCode: string;
  entryKind: string;
};

export type WordSenseDto = {
  id: string;
  partOfSpeechId: string | null;
  partOfSpeechCode: string | null;
  partOfSpeechName: string | null;
  definitionText: string | null;
  usageNote: string | null;
  registerLabel: string | null;
  domainLabel: string | null;
  displayOrder: number;
  translations: SenseTranslationDto[];
  examples: ExampleSentenceDto[];
  forms: WordFormDto[];
  grammarProfiles: GrammarProfileDto[];
  pronunciations: PronunciationDto[];
};

export type SenseTranslationDto = {
  id: string;
  targetLanguageCode: string;
  translationText: string;
  normalizedTranslationText: string;
  usageNote: string | null;
  registerLabel: string | null;
  confidence: number | null;
  displayOrder: number;
  isSaved: boolean;
};

export type WordFormDto = {
  id: string;
  senseId: string | null;
  formType: string;
  formText: string;
  normalizedFormText: string;
  partOfSpeechId: string | null;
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
  senseId: string;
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
  senseId: string | null;
  partOfSpeechId: string | null;
  article: string | null;
  grammaticalGender: string | null;
  pluralForm: string | null;
  auxiliaryVerb: string | null;
  isIrregular: boolean | null;
  isReflexive: boolean | null;
  isSeparable: boolean | null;
  transitivity: string | null;
  conjugationClass: string | null;
  comparative: string | null;
  superlative: string | null;
  notes: string | null;
  featuresJson: string | null;
};

export type PronunciationDto = {
  id: string;
  text: string;
  normalizedText: string;
  ipa: string | null;
  accent: string | null;
  region: string | null;
  audioUrl: string | null;
  audioFormat: string | null;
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
