import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { DictionaryDetailsRequest, DictionaryLexemeMatchDto, WordSenseDto } from "../../api/types";
import { detailsKey, type DetailState } from "./hooks/useDictionaryDetails";
import { DetailStatus } from "./WordDetailRequests";
import { DictionaryAudioButton, type DictionaryAudioState } from "./DictionaryAudio";
import type { DictionaryLearningActions } from "./DictionaryPresentationTypes";

export function DictionaryMeaningPanel({ match, sense, translationId, referenceLanguage, states, load, audio, actions, onSearchWord, onConjugation }: {
  match: DictionaryLexemeMatchDto; sense: WordSenseDto; translationId: string; referenceLanguage: string;
  states: Record<string, DetailState>; load: (request: DictionaryDetailsRequest) => unknown;
  audio: DictionaryAudioState; actions: DictionaryLearningActions;
  onSearchWord: (text: string, language: string) => unknown; onConjugation: () => void;
}) {
  const { t } = useTranslation();
  const [collectionId, setCollectionId] = useState("");
  const [added, setAdded] = useState<string[]>([]);
  const [failed, setFailed] = useState<string | null>(null);
  const request: DictionaryDetailsRequest = { wordLexemeId: match.lexeme.id, wordSenseId: sense.id,
    referenceLanguage, component: "sense_details", selector: null };
  const grammarRequest: DictionaryDetailsRequest = { ...request, component: "grammar_morphology", selector: { section: "sense_valency" } };
  const state = states[detailsKey(request)]; const grammar = states[detailsKey(grammarRequest)];
  const supported = match.word.languageCode === "de" && referenceLanguage === "en" && match.lexeme.partOfSpeechCode === "verb";
  const selectedTranslation = sense.translations.find(translation => translation.id === translationId);
  const definition = selectedTranslation?.referenceDefinitionStatus === "ready" && selectedTranslation.referenceDefinition?.languageCode === referenceLanguage
    ? selectedTranslation.referenceDefinition.text : null;
  const relations = (match.lexeme.lexicalRelations ?? []).filter(r => r.wordSenseId === sense.id && r.targetLanguage === match.word.languageCode);
  const ownsExample = (example: WordSenseDto["examples"][number]) =>
    (!example.senseId || example.senseId === sense.id)
    && (!example.senseTranslationId || example.senseTranslationId === translationId)
    && (example.senseId === sense.id || example.senseTranslationId === translationId);
  const examples = [...new Map([...sense.examples, ...match.lexeme.examples].filter(ownsExample)
    .map(example => [example.id, example])).values()].sort((a, b) => a.displayOrder - b.displayOrder);
  const patterns = grammar?.result?.grammarSection?.senseValency.flatMap(v => v.complements).filter(c => c.pattern) ?? [];
  const targetCollection = actions.collections.some(c => c.id === collectionId) ? collectionId : actions.collections[0]?.id ?? "";
  return <div className="meaning-panel-content">
    {definition && <p className="meaning-panel-definition" lang={referenceLanguage} dir="auto">{definition}</p>}
    <div className="meaning-panel-translations">{sense.translations.filter(translation => translation.id === translationId).map(translation => {
      const saved = actions.vocabulary.find(v => v.senseTranslationId === translation.id);
      const key = translation.id + ":" + targetCollection;
      const member = added.includes(key) || !!saved && actions.selectedCollectionId === targetCollection
        && actions.collectionItems.some(item => item.userMeaningId === saved.id);
      return <div className="meaning-translation-actions" key={translation.id}>
        <strong dir="auto">{translation.translationText}</strong>
        <div className="meaning-action-row">
          <button type="button" disabled={!actions.canSave || !!saved || actions.savingIds.includes(translation.id)}
            onClick={() => void actions.save(translation)}>{t(saved ? "common.states.saved" : "common.buttons.save")}</button>
          <label><span className="visually-hidden">{t("dictionary.presentation.collectionFor", { text: translation.translationText })}</span>
            <select value={targetCollection} disabled={!actions.collections.length || actions.collectionsBusy}
              onChange={event => { setCollectionId(event.target.value); setFailed(null); }}>
              {!actions.collections.length && <option value="">{t("collections.placeholders.selectCollection")}</option>}
              {actions.collections.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
          </label>
          <button type="button" className="secondary-button" disabled={!saved || !targetCollection || member
            || actions.collectionsBusy || !actions.canUseCollections} onClick={async () => {
              if (!saved) return; setFailed(null);
              if (await actions.addToCollection(targetCollection, saved.id)) setAdded(old => [...old, key]);
              else setFailed(translation.id);
            }}>{t(member ? "workspace.alreadyAdded" : "workspace.addTo")}</button>
        </div>
        {!saved && <small>{t("dictionary.presentation.saveBeforeCollection")}</small>}
        {failed === translation.id && <p role="alert">{actions.collectionMessage || t("dictionary.presentation.collectionFailed")}</p>}
        {translation.usageNote && <p dir="auto">{translation.usageNote}</p>}
      </div>;
    })}</div>
    <DetailStatus state={state} retry={() => void load(request)} />
    {supported && state?.status === "partial" && <button className="secondary-button" onClick={() => void load(request)}>{t("dictionary.lazy.retry")}</button>}
    <div className="meaning-grammar-actions">
      {supported && <button className="secondary-button" onClick={onConjugation}>{t("dictionary.presentation.conjugation")}</button>}
      {supported && <button className="secondary-button" onClick={() => void load(grammarRequest)}>{t("dictionary.lazy.valency")}</button>}
    </div>
    <DetailStatus state={grammar} retry={() => void load(grammarRequest)} />
    {grammar?.result?.grammarSection?.senseValency.map((v, i) => <div className="meaning-valency" key={i} dir="auto">
      <p>{[v.transitivity, ...v.auxiliaries].filter(Boolean).join(" · ")}</p>
      {v.complements.filter(c => !c.pattern).map((c, j) => <p key={j}>{[c.kind, c.preposition, c.case, c.requirement].filter(Boolean).join(" · ")}</p>)}
      {v.note && <p>{v.note}</p>}
    </div>)}
    {["synonym", "antonym"].map(kind => <section className={"meaning-relations " + kind} key={kind}>
      <h5>{t("dictionary.details." + kind)}</h5>
      <div className="meaning-relation-chips">{relations.filter(r => r.relationType === kind).map(r =>
        <button key={r.id} type="button" onClick={() => void onSearchWord(r.targetText, r.targetLanguage)}><bdi>{r.targetText}</bdi></button>)}</div>
      {!relations.some(r => r.relationType === kind) && <p className="meaning-empty">{t(state?.status === "ready" ? "dictionary.lazy.noRelation" : "dictionary.presentation.notAvailable")}</p>}
    </section>)}
    <details className="meaning-usage" open={patterns.length > 0 || undefined}>
      <summary>{t("dictionary.presentation.usage")}</summary>
      {sense.usageNote && <p dir="auto">{sense.usageNote}</p>}
      {patterns.map((c, i) => <div className="meaning-pattern" key={i}><strong dir="auto">{c.pattern}</strong>
        <p dir="auto">{[c.preposition, c.case, c.requirement].filter(Boolean).join(" · ")}</p></div>)}
      {!sense.usageNote && !patterns.length && <p className="meaning-empty">{t("dictionary.presentation.notAvailable")}</p>}
    </details>
    <section className="meaning-examples"><h5>{t("dictionary.details.examples")}</h5>
      {examples.length ? examples.map(example => <blockquote key={example.id}>
        <p lang={match.word.languageCode} dir="auto">{example.sourceSentence}</p>
        {example.translatedSentence && <p lang={referenceLanguage} dir="auto">{example.translatedSentence}</p>}
        <DictionaryAudioButton id={"example:" + example.id} label={example.sourceSentence} audio={audio}
          url={match.lexeme.pronunciations.find(p => p.text === example.sourceSentence)?.audioUrl} />
        {example.note && <small dir="auto">{example.note}</small>}
      </blockquote>) : <p className="meaning-empty">{t("dictionary.presentation.noExamples")}</p>}
    </section>
  </div>;
}
