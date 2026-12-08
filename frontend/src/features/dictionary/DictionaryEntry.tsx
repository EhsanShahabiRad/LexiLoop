import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import type { DictionaryDetailsRequest, DictionaryLexemeMatchDto } from "../../api/types";
import { detailsKey, type DetailState } from "./hooks/useDictionaryDetails";
import { DictionaryAudioButton, type DictionaryAudioState } from "./DictionaryAudio";
import { DictionaryMeaningPanel } from "./DictionaryMeaningPanel";
import type { DictionaryLearningActions } from "./DictionaryPresentationTypes";
import { LexemeDetails } from "./LexemeDetails";
import { WordDetailRequests } from "./WordDetailRequests";

export function DictionaryWordHero({ match, referenceLanguage, audio }: {
  match: DictionaryLexemeMatchDto; referenceLanguage: string; audio: DictionaryAudioState;
}) {
  const { t } = useTranslation();
  const pronunciation = match.lexeme.pronunciations.find(p => p.wordFormId === null);
  return <header className="dictionary-word-hero">
    <div className="dictionary-hero-toolbar"><span className="dictionary-result-direction"><bdi>{match.word.languageCode}</bdi> → <bdi>{referenceLanguage}</bdi></span>
      <div className="dictionary-word-heading">
        <h2 className="dictionary-word" id={"word-" + match.lexeme.id}><bdi>{match.word.text}</bdi></h2>
        <p className="dictionary-word-pos"><bdi>{match.lexeme.partOfSpeechName ?? match.lexeme.partOfSpeechCode}</bdi></p>
      </div>
      <DictionaryAudioButton id={"word:" + match.lexeme.id} url={pronunciation?.audioUrl} label={match.word.text} audio={audio} />
    </div>
    {pronunciation?.ipa && <p className="dictionary-ipa" dir="ltr">{pronunciation.ipa}</p>}
    {match.matchType === "inflected_form" && <p>{t("workspace.formOf", { text: match.matchedText, word: match.word.text })}</p>}
  </header>;
}

export function DictionaryEntry({ match, referenceLanguage, showHero, states, load, audio, actions, onSearchWord, selectedSenseId, selectedTranslationId, onSelectSense }: {
  match: DictionaryLexemeMatchDto; referenceLanguage: string; showHero: boolean;
  selectedSenseId: string | null; selectedTranslationId: string | null;
  onSelectSense: (senseId: string, translationId: string) => void;
  states: Record<string, DetailState>; load: (request: DictionaryDetailsRequest) => unknown;
  audio: DictionaryAudioState; actions: DictionaryLearningActions; onSearchWord: (text: string, language: string) => unknown;
}) {
  const { t } = useTranslation();
  const [panelOpen, setPanelOpen] = useState(true); const [wordOpen, setWordOpen] = useState(false);
  const panel = useRef<HTMLDetailsElement>(null); const wordDetails = useRef<HTMLDivElement>(null);
  const selectedSense = match.lexeme.senses.find(sense => sense.id === selectedSenseId);
  const selectedTranslation = selectedSense?.translations.find(translation => translation.id === selectedTranslationId);
  const supported = match.word.languageCode === "de" && referenceLanguage === "en" && match.lexeme.partOfSpeechCode === "verb";
  const request = (id: string): DictionaryDetailsRequest => ({ wordLexemeId: match.lexeme.id, wordSenseId: id,
    referenceLanguage, component: "sense_details", selector: null });
  const principal: DictionaryDetailsRequest = { wordLexemeId: match.lexeme.id, wordSenseId: null, referenceLanguage,
    component: "grammar_morphology", selector: { section: "principal_parts" } };
  const principalData = states[detailsKey(principal)]?.result?.grammarSection?.principalParts ?? [];
  const principalParts = ["infinitive", "present_3sg", "preterite", "past_participle", "auxiliary"].map(key => {
    const assessed = principalData.find(f => f.key === key && f.assessmentStatus === "known");
    const stored = key === "auxiliary" ? match.lexeme.grammarProfiles.map(p => p.primaryAuxiliaryVerb).filter(Boolean)
      : match.lexeme.forms.filter(f => f.formType === key).map(f => f.formText);
    return { key, values: [...new Set(assessed?.values.length ? assessed.values : stored)] };
  }).filter(part => part.values.length);
  function focusPanel() {
    panel.current?.scrollIntoView?.({ block: "start", behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth" });
    panel.current?.querySelector("summary")?.focus({ preventScroll: true });
  }
  useEffect(() => {
    if (!selectedSenseId) return;
    setPanelOpen(true); focusPanel();
  }, [selectedSenseId, selectedTranslationId]);
  function select(id: string, translationId: string) {
    setPanelOpen(true); onSelectSense(id, translationId);
    if (supported) void load(request(id));
    if (selectedSenseId === id && selectedTranslationId === translationId) focusPanel();
  }
  function conjugation() {
    setWordOpen(true); if (supported) void load(principal);
    wordDetails.current?.scrollIntoView?.({ block: "start", behavior: "smooth" });
  }
  return <article className="dictionary-entry" aria-labelledby={"word-" + match.lexeme.id}>
    {showHero && <DictionaryWordHero match={match} referenceLanguage={referenceLanguage} audio={audio} />}
    <section className="dictionary-meanings" aria-label={t("dictionary.result.meaningsTitle")}>
      <h3>{t("dictionary.result.meaningsTitle")}</h3>
      <div className="dictionary-sense-grid">{match.lexeme.senses.flatMap(sense => sense.translations.map(translation => {
        const definition = translation.referenceDefinitionStatus === "ready" && translation.referenceDefinition?.languageCode === referenceLanguage
          ? translation.referenceDefinition : null;
        const state = states[detailsKey(request(sense.id))];
        const status = state?.status === "loading" || state?.status === "pending" || translation.referenceDefinitionStatus === "pending" ? "pending"
          : state?.status === "needs_review" || translation.referenceDefinitionStatus === "needs_review" ? "needs_review"
          : state?.status === "unavailable" || translation.referenceDefinitionStatus === "unavailable" ? "unavailable" : "missing";
        const panelId = "panel-" + match.lexeme.id + "-" + sense.id;
        const headingId = "meaning-" + match.lexeme.id + "-" + sense.id + "-" + translation.id;
        const selected = selectedSenseId === sense.id && selectedTranslationId === translation.id;
        return <section className={"sense-group dictionary-sense-card" + (selected ? " is-selected" : "")} key={sense.id + ":" + translation.id} aria-labelledby={headingId}>
          <header className="sense-card-header"><h4 id={headingId}>{match.lexeme.partOfSpeechName ?? match.lexeme.partOfSpeechCode}</h4></header>
          <div className="sense-card-body">
            {definition ? <p className="sense-card-definition" dir="auto" lang={referenceLanguage}><bdi>{definition.text}</bdi></p>
              : <p className="sense-card-definition" role="status">{t("dictionary.definition." + status)}</p>}
            <div className="dictionary-meaning-card">
              <div className="dictionary-meaning-content"><strong><bdi>{translation.translationText}</bdi></strong></div>
            </div>
          </div>
          <button type="button" className="sense-card-select" aria-expanded={selected && panelOpen}
            aria-controls={selected ? panelId : undefined} aria-label={t("dictionary.presentation.openMeaning", { text: translation.translationText })}
            onClick={() => select(sense.id, translation.id)} />
        </section>;
      }))}</div>
    </section>
    {principalParts.length > 0 && <dl className="dictionary-principal-chips">{principalParts.map(part => <div key={part.key}>
      <dt>{t("dictionary.lazy.feature." + part.key)}</dt><dd dir="auto">{part.values.join(", ")}</dd>
    </div>)}</dl>}
    <div className="dictionary-detail-stack">{selectedSense && selectedTranslation &&
      <details className="meaning-detail-panel is-selected"
        id={"panel-" + match.lexeme.id + "-" + selectedSense.id} open={panelOpen} ref={panel}
        onToggle={event => {
          const open = event.currentTarget.open;
          if (open === panelOpen) return;
          setPanelOpen(open);
          if (open && supported) void load(request(selectedSense.id));
        }}>
        <summary><span className="meaning-panel-pos">{match.lexeme.partOfSpeechName ?? match.lexeme.partOfSpeechCode}</span>
          <strong>{selectedTranslation.translationText}</strong>
        </summary>
        <DictionaryMeaningPanel key={selectedTranslation.id} match={match} sense={selectedSense} translationId={selectedTranslation.id} referenceLanguage={referenceLanguage} states={states}
          load={load} audio={audio} actions={actions} onSearchWord={onSearchWord} onConjugation={conjugation} />
      </details>}</div>
    <div className="dictionary-shared-word" ref={wordDetails}>
      <LexemeDetails lexeme={match.lexeme} referenceLanguage={referenceLanguage} open={wordOpen} onOpenChange={setWordOpen}
        onOpen={supported ? () => void load(principal) : undefined}>
        {supported && <WordDetailRequests match={match} referenceLanguage={referenceLanguage} states={states} load={load} />}
      </LexemeDetails>
    </div>
  </article>;
}
