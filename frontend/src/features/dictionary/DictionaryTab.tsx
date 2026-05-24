import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type {
  DictionaryLookupResultDto,
  MeaningDto,
  UserLanguagePairDto,
} from "../../api/types";
import { EmptyState } from "../../components/ui/EmptyState";

type DictionaryTabProps = {
  selectedPair: UserLanguagePairDto | null;
  lookupText: string;
  lookupResult: DictionaryLookupResultDto | null;
  onLookupTextChange: (value: string) => void;
  onLookup: (event: FormEvent<HTMLFormElement>) => void | Promise<void>;
  onSaveMeaning: (meaning: MeaningDto) => void | Promise<void>;
};

export function DictionaryTab({
  selectedPair,
  lookupText,
  lookupResult,
  onLookupTextChange,
  onLookup,
  onSaveMeaning,
}: DictionaryTabProps) {
  const { t } = useTranslation();

  return (
    <section className="tab-panel dictionary-view">
      <div className="panel lookup-panel primary-panel">
        <div className="panel-title">
          <h2>{t("dictionary.search.title")}</h2>
          <span>
            {selectedPair
              ? `${selectedPair.sourceLanguage.code} -> ${selectedPair.targetLanguage.code}`
              : t("dictionary.search.choosePair")}
          </span>
        </div>
        <form
          className="inline-form lookup-form"
          onSubmit={(event) => void onLookup(event)}
        >
          <label>
            {t("dictionary.search.textLabel")}
            <input
              value={lookupText}
              onChange={(event) => onLookupTextChange(event.target.value)}
              placeholder={t("dictionary.search.placeholder")}
            />
          </label>
          <button type="submit" disabled={!selectedPair}>
            {t("dictionary.search.action")}
          </button>
        </form>
        {lookupResult ? (
          <div className="result-block word-card">
            <div className="muted-line">
              {lookupResult.sourceLanguage} <span aria-hidden="true">&rarr;</span>{" "}
              {lookupResult.targetLanguage}
              {lookupResult.isCached
                ? ` ${t("dictionary.result.cached")}`
                : ` ${t("dictionary.result.new")}`}
            </div>
            <h3>{lookupResult.text}</h3>
            {lookupResult.meanings.length === 0 && (
              <p>{t("dictionary.result.noMeanings")}</p>
            )}
            {lookupResult.meanings.map((meaning) => (
              <div className="meaning-row" key={meaning.id}>
                <div>
                  <strong>{meaning.meaningText}</strong>
                  <small>{meaning.partOfSpeechName}</small>
                </div>
                <button type="button" onClick={() => void onSaveMeaning(meaning)}>
                  {t("common.buttons.save")}
                </button>
              </div>
            ))}
          </div>
        ) : (
          <EmptyState
            title={t("dictionary.empty.title")}
            description={t("dictionary.empty.description")}
          />
        )}
      </div>
    </section>
  );
}
