import { useEffect, useState } from "react";
import type { ApiClient } from "../../api/client";
import type { LeitnerCardDto, UserLanguagePairDto } from "../../api/types";

export function useReviewPronunciation(card: LeitnerCardDto | undefined, pair: UserLanguagePairDto, client: ApiClient) {
  const key = card ? pair.id + ":" + card.senseTranslationId : "";
  const [stored, setStored] = useState<{ key: string; ipa: string | null; audioUrl: string | null } | null>(null);
  useEffect(() => {
    let active = true;
    if (!card) return;
    void client.lookupDictionary(pair.sourceLanguage.code, pair.targetLanguage.code, card.wordText, pair.id)
      .then(result => {
        const owner = result.matches.find(match => match.lexeme.senses.some(sense =>
          sense.translations.some(translation => translation.id === card.senseTranslationId)));
        const pronunciation = owner?.lexeme.pronunciations.find(item => item.wordFormId === null);
        if (active) setStored({ key, ipa: pronunciation?.ipa ?? null, audioUrl: pronunciation?.audioUrl ?? null });
      }).catch(() => { if (active) setStored(null); });
    return () => { active = false; };
  }, [key, card?.wordText, client, pair.id, pair.sourceLanguage.code, pair.targetLanguage.code]);
  return stored?.key === key ? stored : null;
}
