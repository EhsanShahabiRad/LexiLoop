import type { ApiClient } from "../src/api/client";
import type { CollectionDto, CollectionItemDto, DictionaryResolutionResultDto, SessionUser,
  UserLanguagePairDto, UserMeaningDto } from "../src/api/types";

export const user: SessionUser = { id: "local-user-a", email: "learner@example.test",
  displayName: "Test Learner", isEmailVerified: true, photoUrl: null, role: "User" };
export const languages = [
  { id: "de", code: "de", name: "German", nativeName: "Deutsch", sortOrder: 1 },
  { id: "en", code: "en", name: "English", nativeName: "English", sortOrder: 2 },
  { id: "fr", code: "fr", name: "French", nativeName: "Français", sortOrder: 3 },
];
export const pair: UserLanguagePairDto = { id: "pair-a", sourceLanguage: languages[0],
  targetLanguage: languages[1], isPreferred: false, createdAtUtc: "2026-12-01T10:00:00Z" };
export const otherPair: UserLanguagePairDto = { ...pair, id: "pair-b", targetLanguage: languages[2] };
export const result: DictionaryResolutionResultDto = {
  queryText: "geht", queryLanguage: "de", learningLanguage: "de", referenceLanguage: "en",
  status: "resolved", matches: [{
    matchType: "inflected_form", matchedText: "geht", matchedFormIds: ["form-a"],
    word: { id: "word-a", text: "gehen", normalizedText: "gehen", languageCode: "de" },
    lexeme: { id: "lexeme-a", partOfSpeechId: "verb", partOfSpeechCode: "verb", partOfSpeechName: "Verb",
      entryKind: "lemma", lexemeKey: null, displayOrder: 0,
      senses: [{ id: "sense-a", definitionText: "to move on foot", usageNote: null,
        registerLabel: "neutral", domainLabel: null, displayOrder: 0, examples: [],
        translations: [{ id: "translation-a", targetLanguageCode: "en", translationText: "to go",
          normalizedTranslationText: "to go", usageNote: "movement", registerLabel: null, displayOrder: 0, isSaved: false }] }],
      forms: [{ id: "form-a", formType: "finite", formText: "geht", normalizedFormText: "geht", tense: "present",
        mood: "indicative", grammaticalPerson: "third", grammaticalNumber: "singular", grammaticalGender: null,
        grammaticalCase: null, degree: null, grammarNote: null, featuresJson: null, displayOrder: 0 }],
      grammarProfiles: [{ id: "grammar-a", profileType: "verb", coverageStatus: null, article: null,
        grammaticalGender: null, primaryAuxiliaryVerb: "sein", isIrregular: true, isReflexive: false,
        isSeparable: false, transitivity: "intransitive", conjugationClass: "strong", notes: null, featuresJson: null }],
      pronunciations: [{ id: "pronunciation-a", wordFormId: null, text: "gehen", normalizedText: "gehen",
        ipa: "/ˈɡeːən/", accent: "standard", region: null, audioUrl: null, audioFormat: null, featuresJson: null }],
      examples: [{ id: "example-a", senseId: null, senseTranslationId: null, sourceSentence: "Wir gehen nach Hause.",
        normalizedSourceSentence: "wir gehen nach hause.", translatedSentence: "We are going home.",
        normalizedTranslatedSentence: "we are going home.", difficultyLevel: "A1", note: null, displayOrder: 0 }],
      lexicalRelations: [{ id: "relation-a", wordSenseId: "sense-a", relationType: "synonym", targetText: "laufen",
        targetLanguage: "de", targetWordId: null, targetWordLexemeId: null, targetSenseId: null, resolutionStatus: "unresolved" },
        { id: "relation-b", wordSenseId: null, relationType: "antonym", targetText: "bleiben", targetLanguage: "de",
          targetWordId: null, targetWordLexemeId: null, targetSenseId: null, resolutionStatus: "unresolved" }],
      componentStates: [],
    },
  }],
};
export const meaning: UserMeaningDto = {
  id: "meaning-a", languagePairId: pair.id, senseTranslationId: "translation-a", senseId: "sense-a",
  wordId: "word-a", wordText: "gehen", normalizedWordText: "gehen", translationText: "to go",
  normalizedTranslationText: "to go", sourceLanguageCode: "de", targetLanguageCode: "en",
  partOfSpeechId: "verb", partOfSpeechCode: "verb", partOfSpeechName: "Verb", learningStatus: 0,
  reviewCount: 0, correctCount: 0, incorrectCount: 0, lastReviewedAtUtc: null, nextReviewAtUtc: null,
  addedAtUtc: "2026-12-01T10:00:00Z", updatedAtUtc: "2026-12-01T10:00:00Z",
};

export function fixtureClient() {
  let languagePairs = structuredClone([pair, otherPair]);
  let vocabulary: UserMeaningDto[] = [];
  let collections: CollectionDto[] = [{ id: "leitner", languagePairId: pair.id, name: "Leitner",
    kind: 2, color: null, isSystem: true, tags: [], createdAtUtc: meaning.addedAtUtc, updatedAtUtc: meaning.addedAtUtc }];
  let items: CollectionItemDto[] = [];
  let nextId = 0;
  const client: ApiClient = {
    getLeitnerDeck: async () => ({ totalCount: 0, dueCount: 0, reviewedCount: 0, correctCount: 0, incorrectCount: 0,
      boxes: [1,2,3,4,5].map(box => ({ box, count: 0 })), cards: [] }),
    submitLeitnerReview: async () => { throw new Error("Review submission must be configured by the test"); },
    synchronizeSession: async () => user,
    requestDictionaryDetails: async body => ({ status: "ready", wordLexemeId: body.wordLexemeId, wordSenseId: body.wordSenseId,
      component: body.component, requestId: null, reasonCode: null, match: { ...structuredClone(result.matches[0]),
        lexeme: { ...structuredClone(result.matches[0].lexeme),
          senses: body.wordSenseId ? structuredClone(result.matches[0].lexeme.senses).filter(s => s.id === body.wordSenseId) : [] } } }),
    readDictionaryDetails: async () => { throw new Error("Unexpected details polling in this fixture"); },
    continueDictionaryCore: async () => { throw new Error("Unexpected continuation in this fixture"); },
    readDictionaryCore: async () => { throw new Error("Unexpected core polling in this fixture"); },
    getLanguages: async () => languages,
    getLanguagePairs: async () => structuredClone(languagePairs),
    setPreferredLanguagePair: async id => {
      if (!languagePairs.some(pair => pair.id === id)) throw new Error("Pair not found");
      languagePairs = languagePairs.map(pair => ({ ...pair, isPreferred: pair.id === id }));
      return structuredClone(languagePairs.find(pair => pair.id === id)!);
    },
    createLanguagePair: async body => {
      const created = { ...pair, id: "new-pair", isPreferred: true,
        sourceLanguage: languages.find(item => item.id === body.sourceLanguageId)!,
        targetLanguage: languages.find(item => item.id === body.targetLanguageId)! };
      languagePairs = [...languagePairs.map(pair => ({ ...pair, isPreferred: false })), created];
      return structuredClone(created);
    },
    resolveDictionary: async body => ({ ...structuredClone(result), queryText: body.text, queryLanguage: body.queryLanguage }),
    lookupDictionary: async () => ({ queryText: "geht", sourceLanguage: "de", targetLanguage: "en",
      isCached: true, found: true, matches: result.matches }),
    getVocabulary: async id => structuredClone(vocabulary.filter(item => item.languagePairId === id)),
    saveMeaning: async body => {
      const target = collections.find(item => item.languagePairId === body.languagePairId
        && (body.collectionId ? item.id === body.collectionId : item.isSystem && item.kind === 2));
      if (!target) throw new Error("Collection not found");
      const saved = vocabulary.find(item => item.languagePairId === body.languagePairId
        && item.senseTranslationId === body.senseTranslationId)
        ?? { ...meaning, id: "meaning-" + body.senseTranslationId, languagePairId: body.languagePairId,
          senseTranslationId: body.senseTranslationId };
      vocabulary = [...vocabulary.filter(item => item.id !== saved.id), saved];
      if (!items.some(item => item.collectionId === target.id && item.userMeaningId === saved.id))
        items = [...items, toItem(target.id, saved)];
      return structuredClone(saved);
    },
    removeUserMeaning: async id => { vocabulary = vocabulary.filter(item => item.id !== id); items = items.filter(item => item.userMeaningId !== id); },
    getCollections: async id => structuredClone(collections.filter(item => item.languagePairId === id)),
    createCollection: async body => {
      if (collections.some(item => item.languagePairId === body.languagePairId && item.name.toLowerCase() === body.name.toLowerCase()))
        throw new Error("A collection with this name already exists.");
      const created: CollectionDto = { ...collections[0], ...body, id: "collection-" + ++nextId, kind: 1, isSystem: false,
        color: body.color ?? null, tags: body.tags ?? [] };
      collections = [...collections, created]; return structuredClone(created);
    },
    renameCollection: async (id, body) => {
      const current = collections.find(item => item.id === id)!;
      if (current.isSystem) throw new Error("System collection cannot be renamed.");
      const renamed = { ...current, name: body.name };
      collections = collections.map(item => item.id === id ? renamed : item); return structuredClone(renamed);
    },
    deleteCollection: async id => {
      if (collections.find(item => item.id === id)?.isSystem) throw new Error("System collection cannot be deleted.");
      collections = collections.filter(item => item.id !== id); items = items.filter(item => item.collectionId !== id);
    },
    getCollectionItems: async id => structuredClone(items.filter(item => item.collectionId === id)),
    addCollectionItem: async (id, meaningId) => {
      const item = toItem(id, vocabulary.find(value => value.id === meaningId)!);
      items = [...items.filter(value => !(value.collectionId === id && value.userMeaningId === meaningId)), item];
      return structuredClone(item);
    },
    removeCollectionItem: async (id, meaningId) => { items = items.filter(item => !(item.collectionId === id && item.userMeaningId === meaningId)); },
  };
  return client;
}
function toItem(collectionId: string, value: UserMeaningDto): CollectionItemDto {
  return { ...value, id: collectionId + ":" + value.id, collectionId, userMeaningId: value.id };
}
