import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { DictionaryDetailsRequest, DictionaryGrammarSelector, DictionaryLexemeMatchDto } from "../../api/types";
import { detailsKey, type DetailState } from "./hooks/useDictionaryDetails";

export function DetailStatus({ state, retry }: { state?: DetailState; retry: () => void }) {
  const { t } = useTranslation();
  if (!state) return null;
  return <div className="dictionary-detail-status" role="status">
    <p>{t("dictionary.lazy." + (["loading", "pending", "ready", "partial", "needs_review"].includes(state.status) ? state.status : "unavailable"))}</p>
    {(state.status === "unavailable" || state.status === "pending") &&
      <button className="secondary-button" onClick={retry}>{t("dictionary.lazy.retry")}</button>}
  </div>;
}

export function WordDetailRequests({ match, referenceLanguage, states, load }: {
  match: DictionaryLexemeMatchDto; referenceLanguage: string; states: Record<string, DetailState>;
  load: (request: DictionaryDetailsRequest) => unknown;
}) {
  const { t } = useTranslation();
  const [mood, setMood] = useState("indicative");
  const [tense, setTense] = useState("present");
  const [person, setPerson] = useState("first");
  const [number, setNumber] = useState("singular");
  const request = (selector: DictionaryGrammarSelector | null, component: DictionaryDetailsRequest["component"] = "grammar_morphology"): DictionaryDetailsRequest =>
    ({ wordLexemeId: match.lexeme.id, wordSenseId: null, referenceLanguage, component, selector });
  const principal = request({ section: "principal_parts" });
  const classification = request({ section: "classification" });
  const pronunciation = request(null, "pronunciation");
  const slot = request({ section: "active_slot", mood, tense, person, number: person === "formal" ? null : number });
  const tenses: Record<string, string[]> = {
    indicative: ["present", "preterite", "perfect", "pluperfect", "future_i", "future_ii"],
    subjunctive_i: ["present", "perfect", "future_i", "future_ii"],
    subjunctive_ii: ["preterite", "pluperfect", "wuerde_present", "wuerde_perfect"],
    imperative: ["present"],
  };
  function grammarTable(value?: DetailState) {
    const data = value?.result?.grammarSection;
    if (!data) return null;
    const rows = [...data.classification, ...data.principalParts].map(f => ({
      label: t("dictionary.lazy.feature." + f.key),
      text: f.values.join(", ") || t("dictionary.lazy." + f.assessmentStatus), note: f.note,
    }));
    rows.push(...data.activeParadigms.map(f => ({ label: t("dictionary.lazy.selectedForm"),
      text: f.forms.join(", ") || t("dictionary.lazy." + f.assessmentStatus), note: f.note })));
    if (!rows.length) return null;
    return <div className="detail-table-scroll" role="region" aria-label={t("dictionary.lazy.grammarData")} tabIndex={0}>
      <table className="detail-table"><caption>{t("dictionary.lazy.grammarData")}</caption>
        <thead><tr><th scope="col">{t("dictionary.details.property")}</th><th scope="col">{t("dictionary.details.value")}</th>
          <th scope="col">{t("dictionary.details.notes")}</th></tr></thead>
        <tbody>{rows.map((r, i) => <tr key={i}><th scope="row">{r.label}</th><td><bdi>{r.text}</bdi></td><td><bdi>{r.note}</bdi></td></tr>)}</tbody>
      </table>
    </div>;
  }
  return <section className="word-detail-requests" aria-label={t("dictionary.lazy.loadSections")}>
    <div className="detail-request-actions">
      <button onClick={() => void load(principal)}>{t("dictionary.lazy.principalParts")}</button>
      <button onClick={() => void load(classification)}>{t("dictionary.lazy.classification")}</button>
      <button onClick={() => void load(pronunciation)}>{t("dictionary.lazy.pronunciation")}</button>
    </div>
    {[principal, classification, pronunciation].map(r => <div key={detailsKey(r)}>
      <DetailStatus state={states[detailsKey(r)]} retry={() => void load(r)} />
      {grammarTable(states[detailsKey(r)])}
    </div>)}
    <fieldset className="detail-slot-controls"><legend>{t("dictionary.lazy.selectedForm")}</legend>
      <label>{t("dictionary.details.mood")}<select value={mood} onChange={e => {
        const next = e.target.value; setMood(next); setTense(tenses[next][0]);
        setPerson(next === "imperative" ? "second" : "first"); setNumber("singular");
      }}>{Object.keys(tenses).map(x => <option key={x} value={x}>{t("dictionary.lazy.slot." + x)}</option>)}</select></label>
      <label>{t("dictionary.details.tense")}<select value={tense} onChange={e => setTense(e.target.value)}>
        {tenses[mood].map(x => <option key={x} value={x}>{t("dictionary.lazy.slot." + x)}</option>)}</select></label>
      <label>{t("dictionary.details.person")}<select value={person} onChange={e => {
        setPerson(e.target.value); if (mood === "imperative" && e.target.value === "first") setNumber("plural");
      }}>{(mood === "imperative" ? ["first", "second", "formal"] : ["first", "second", "third"])
        .map(x => <option key={x} value={x}>{t("dictionary.lazy.slot." + x)}</option>)}</select></label>
      {person !== "formal" && <label>{t("dictionary.details.number")}<select value={number}
        onChange={e => setNumber(e.target.value)}>
        {(mood === "imperative" && person === "first" ? ["plural"] : ["singular", "plural"])
          .map(x => <option key={x} value={x}>{t("dictionary.lazy.slot." + x)}</option>)}</select></label>}
      <button onClick={() => void load(slot)}>{t("dictionary.lazy.loadForm")}</button>
    </fieldset>
    <DetailStatus state={states[detailsKey(slot)]} retry={() => void load(slot)} />
    {grammarTable(states[detailsKey(slot)])}
  </section>;
}
