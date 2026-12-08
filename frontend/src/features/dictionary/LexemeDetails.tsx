import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import type { DictionaryLexemeMatchDto } from "../../api/types";

type DetailRow = { id: string; cells: ReactNode[] };

function DetailsTable({ title, headers, rows, rowHeaders = false }: {
  title: string; headers: string[]; rows: DetailRow[]; rowHeaders?: boolean;
}) {
  return (
    <div className="detail-table-scroll" role="region" aria-label={title} tabIndex={0}>
      <table className={rowHeaders ? "detail-table detail-properties" : "detail-table"}>
        <caption>{title}</caption>
        <thead><tr>{headers.map(header => <th scope="col" key={header}>{header}</th>)}</tr></thead>
        <tbody>{rows.map(row => <tr key={row.id}>
          {row.cells.map((cell, index) => rowHeaders && index === 0
            ? <th scope="row" key={index}>{cell}</th>
            : <td key={index}>{cell}</td>)}
        </tr>)}</tbody>
      </table>
    </div>
  );
}

export function LexemeDetails({ lexeme, children, onOpen, open, onOpenChange, referenceLanguage }: { lexeme: DictionaryLexemeMatchDto["lexeme"];
  children?: ReactNode; onOpen?: () => void; open?: boolean; onOpenChange?: (open: boolean) => void; referenceLanguage?: string }) {
  const { t } = useTranslation();
  const label = (key: string) => t("dictionary.details." + key);
  const text = (value: string | null | undefined) => value?.trim()
    ? <bdi>{value}</bdi>
    : <span className="missing-detail" aria-label={label("notProvided")}>&mdash;</span>;
  const boolean = (value: boolean | null | undefined) => value == null ? null : label(value ? "yes" : "no");
  const forms = [...lexeme.forms].sort((a, b) => a.displayOrder - b.displayOrder);
  const formColumns = ([
    ["formType", "type"], ["tense", "tense"], ["mood", "mood"],
    ["grammaticalPerson", "person"], ["grammaticalNumber", "number"],
    ["grammaticalGender", "gender"], ["grammaticalCase", "case"],
    ["degree", "degree"], ["grammarNote", "notes"],
  ] as const).filter(([field]) => forms.some(form => Boolean(form[field]?.trim())));

  const grammar = lexeme.grammarProfiles.map(profile => ({
    id: profile.id,
    rows: [
      [label("article"), profile.article], [label("gender"), profile.grammaticalGender],
      [label("auxiliary"), profile.primaryAuxiliaryVerb],
      [t("workspace.irregular"), boolean(profile.isIrregular)],
      [t("workspace.reflexive"), boolean(profile.isReflexive)],
      [t("workspace.separable"), boolean(profile.isSeparable)],
      [label("transitivity"), profile.transitivity], [label("conjugationClass"), profile.conjugationClass],
      [label("notes"), profile.notes],
    ].filter((entry): entry is [string, string] => typeof entry[1] === "string" && Boolean(entry[1].trim())),
  })).filter(profile => profile.rows.length > 0);
  const relations = lexeme.lexicalRelations ?? [];
  if (!forms.length && !grammar.length && !lexeme.pronunciations.length && !relations.length && !lexeme.examples.length && !children)
    return null;

  function meaningLabel(senseId: string | null) {
    if (!senseId) return label("wholeEntry");
    const index = lexeme.senses.findIndex(sense => sense.id === senseId);
    if (index < 0) return null;
    const sense = lexeme.senses[index];
    const definition = sense.referenceDefinition;
    return sense.referenceDefinitionStatus === "ready" && definition && definition.languageCode === referenceLanguage
      ? definition.text : t("dictionary.details.meaningNumber", { number: index + 1 });
  }

  return (
    <details className="lexeme-details" open={open} onToggle={event => { onOpenChange?.(event.currentTarget.open); if (event.currentTarget.open) onOpen?.(); }}>
      <summary>{t("workspace.wordDetails")}</summary>
      {children}
      <div className="detail-tables">
        {forms.length > 0 && <DetailsTable title={label(lexeme.partOfSpeechCode === "verb" ? "verbForms" : "forms")}
          headers={[label("form"), ...formColumns.map(([, key]) => label(key))]}
          rows={forms.map(form => ({ id: form.id, cells: [text(form.formText), ...formColumns.map(([field]) => text(form[field]))] }))} />}
        {grammar.map((profile, index) => <DetailsTable key={profile.id}
          title={grammar.length === 1 ? label("grammar") : t("dictionary.details.grammarNumber", { number: index + 1 })}
          headers={[label("property"), label("value")]} rowHeaders
          rows={profile.rows.map(([property, value]) => ({ id: property, cells: [property, text(value)] }))} />)}
        {lexeme.pronunciations.length > 0 && <DetailsTable title={label("pronunciation")}
          headers={[label("text"), label("ipa"), label("accent"), label("region")]}
          rows={lexeme.pronunciations.map(item => ({ id: item.id,
            cells: [text(item.text), text(item.ipa), text(item.accent), text(item.region)] }))} />}
        {relations.length > 0 && <DetailsTable title={label("relatedWords")}
          headers={[label("relationship"), label("word"), label("language"), label("meaning")]}
          rows={relations.map(item => ({ id: item.id, cells: [
            item.relationType === "synonym" || item.relationType === "antonym" ? label(item.relationType) : text(item.relationType),
            text(item.targetText), text(item.targetLanguage), text(meaningLabel(item.wordSenseId)),
          ] }))} />}
        {lexeme.examples.length > 0 && <DetailsTable title={label("examples")}
          headers={[label("sourceSentence"), label("translation"), label("level"), label("notes")]}
          rows={lexeme.examples.map(item => ({ id: item.id, cells: [
            text(item.sourceSentence), text(item.translatedSentence), text(item.difficultyLevel), text(item.note),
          ] }))} />}
      </div>
    </details>
  );
}
