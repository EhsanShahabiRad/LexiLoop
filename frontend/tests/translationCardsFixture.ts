import { fixtureClient, result } from "./workspaceFixtures";

// Synthetic preview/test data only; never imported or persisted by the application.
export function translationCardsResult() {
  const response = structuredClone(result);
  response.queryText = "gehen";
  const match = response.matches[0];
  match.matchType = "headword"; match.matchedText = "gehen"; match.matchedFormIds = [];
  const original = match.lexeme.senses[0];
  const definitions: Record<string,string> = { "to go": "to move to a place, on foot in this use", "to walk": "to travel on foot by taking steps",
    "to leave": "to leave a place", "to work": "to operate successfully", "to function": "to perform its intended operation" };
  const meanings = [
    { definition: "sich zu Fuß fortbewegen", referenceDefinition: "to move from one place to another on foot", translations: ["to go", "to walk"] },
    { definition: "einen Ort verlassen", referenceDefinition: "to leave a place", translations: ["to leave"] },
    { definition: "funktionieren", referenceDefinition: "to operate successfully", translations: ["to work", "to function"] },
  ];
  match.lexeme.senses = meanings.map((meaning, index) => ({
    ...structuredClone(original), id: "card-sense-" + index, definitionText: meaning.definition,
    referenceDefinition: { languageCode: "en", text: meaning.referenceDefinition }, referenceDefinitionStatus: "ready",
    registerLabel: null, domainLabel: null, usageNote: null, examples: [],
    translations: meaning.translations.map((text, translation) => ({
      ...structuredClone(original.translations[0]), id: "card-translation-" + index + "-" + translation,
      translationText: text, normalizedTranslationText: text, usageNote: null, isSaved: false,
      referenceDefinition: { languageCode: "en", text: definitions[text] }, referenceDefinitionStatus: "ready",
    })),
  }));
  match.lexeme.lexicalRelations = [];
  return response;
}

export function translationCardsClient() {
  const client = fixtureClient();
  client.resolveDictionary = async () => translationCardsResult();
  const fallback = client.requestDictionaryDetails;
  client.requestDictionaryDetails = async request => {
    if (request.component !== "sense_details") return fallback(request);
    const match = translationCardsResult().matches[0];
    return { status: "ready", wordLexemeId: request.wordLexemeId, wordSenseId: request.wordSenseId,
      component: request.component, requestId: null, reasonCode: null, match: { ...match, lexeme: { ...match.lexeme,
        senses: match.lexeme.senses.filter(s => s.id === request.wordSenseId), forms: [], grammarProfiles: [],
        pronunciations: [], lexicalRelations: [], examples: [] } } };
  };
  return client;
}
