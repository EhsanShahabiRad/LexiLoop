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
  isPreferred: boolean;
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
  corePage?: DictionaryCorePage | null;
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
  referenceDefinition?: { languageCode: string; text: string } | null;
  referenceDefinitionStatus?: "ready" | "missing" | "pending" | "needs_review" | "unavailable";
  definitionText: string | null;
  usageNote: string | null;
  registerLabel: string | null;
  domainLabel: string | null;
  displayOrder: number;
  translations: SenseTranslationDto[];
  examples: ExampleSentenceDto[];
};

export type SenseTranslationDto = {
  referenceDefinition?: { languageCode: string; text: string } | null;
  referenceDefinitionStatus?: "ready" | "missing" | "pending" | "needs_review" | "unavailable";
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
  collectionId?: string;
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


export type DictionaryGrammarSelector = {
  section: "classification" | "principal_parts" | "active_slot" | "sense_valency";
  mood?: string | null; tense?: string | null; person?: string | null; number?: string | null;
};
export type DictionaryDetailsRequest = {
  wordLexemeId: string; wordSenseId: string | null; referenceLanguage: string;
  component: "sense_details" | "grammar_morphology" | "pronunciation";
  selector: DictionaryGrammarSelector | null;
};
export type DictionaryGrammarFeature = { key: string; assessmentStatus: string; values: string[]; note: string | null };
export type DictionaryGrammarSection = {
  classification: DictionaryGrammarFeature[]; principalParts: DictionaryGrammarFeature[];
  activeParadigms: { mood: string; tense: string; person: string; number: string | null;
    assessmentStatus: string; forms: string[]; note: string | null }[];
  senseValency: { senseRef: string; assessmentStatus: string; transitivity: string | null;
    auxiliaries: string[]; complements: {kind: string; requirement: string; case: string | null;
      preposition: string | null; pattern: string | null}[]; note: string | null }[];
};
export type DictionaryDetailsResult = {
  status: string; wordLexemeId: string; wordSenseId: string | null; component: string;
  match: DictionaryLexemeMatchDto | null; requestId: string | null; reasonCode: string | null;
  grammarSection?: DictionaryGrammarSection | null;
};
export type DictionaryCorePage = {
  operationId: string; membershipRevision: number; nextPageNumber: number;
  hasMore: boolean; coverageStatus: string; reasonCode: string | null;
};

export type LeitnerCardDto = {
  userMeaningId: string; senseTranslationId: string; wordText: string; translationText: string;
  referenceDefinition: string | null; partOfSpeechName: string | null; leitnerBox: number;
  reviewCount: number; nextReviewAtUtc: string | null;
};
export type LeitnerDeckDto = {
  totalCount: number; dueCount: number; reviewedCount: number; correctCount: number; incorrectCount: number;
  boxes: { box: number; count: number }[]; cards: LeitnerCardDto[];
};
export type SubmitLeitnerReviewRequest = { languagePairId: string; expectedReviewCount: number; wasCorrect: boolean };
export type LeitnerReviewResultDto = { leitnerBox: number; reviewCount: number; nextReviewAtUtc: string };
