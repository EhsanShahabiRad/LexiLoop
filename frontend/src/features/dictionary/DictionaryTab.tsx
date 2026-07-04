import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type {
  DictionaryLookupResultDto,
  SenseTranslationDto,
  UserLanguagePairDto,
} from "../../api/types";
import { StatusMessage } from "../../components/ui/StatusMessage";
import type { LoadState } from "../../shared/appTypes";
import type { RecentDictionarySearch } from "./hooks/useDictionaryLookup";

type DictionaryTabProps = {
  selectedPair: UserLanguagePairDto | null;
  lookupText: string;
  lookupResult: DictionaryLookupResultDto | null;
  hasLookupAttempted: boolean;
  recentSearches: RecentDictionarySearch[];
  status: LoadState;
  message: string;
  onLookupTextChange: (value: string) => void;
  onLookup: (event: FormEvent<HTMLFormElement>) => void | Promise<void>;
  onRecentSearch: (text: string) => void | Promise<void>;
  onSaveMeaning: (translation: SenseTranslationDto) => void | Promise<void>;
};

export function DictionaryTab({
  selectedPair,
  lookupText,
  lookupResult,
  hasLookupAttempted,
  recentSearches,
  status,
  message,
  onLookupTextChange,
  onLookup,
  onRecentSearch,
  onSaveMeaning,
}: DictionaryTabProps) {
  const { t } = useTranslation();

  return (
    <section className="tab-panel dictionary-view">
      <div className="dictionary-workspace">
        <header className="dictionary-hero">
          <h1>{t("dictionary.search.headline")}</h1>
          <form
            className="dictionary-search-form"
            onSubmit={(event) => void onLookup(event)}
          >
            <label className="dictionary-search-field">
              <span className="visually-hidden">{t("dictionary.search.textLabel")}</span>
              <input
                value={lookupText}
                onChange={(event) => onLookupTextChange(event.target.value)}
                placeholder={t("dictionary.search.placeholder")}
                disabled={!selectedPair}
              />
              <button
                className="dictionary-search-action"
                type="submit"
                disabled={!selectedPair || lookupText.trim().length === 0}
              >
                {t("dictionary.search.action")}
              </button>
            </label>
          </form>
        </header>

        <section className="dictionary-recents" aria-label={t("dictionary.recent.title")}>
          <h2>{t("dictionary.recent.title")}</h2>
          <div className="recent-search-chips">
            {recentSearches.map((search) => (
              <button
                className="recent-search-chip"
                key={`${search.sourceLanguageCode}:${search.targetLanguageCode}:${search.text}`}
                type="button"
                onClick={() => void onRecentSearch(search.text)}
              >
                <bdi>{search.text}</bdi>
              </button>
            ))}
          </div>
        </section>

        {hasLookupAttempted && status === "error" && (
          <StatusMessage status={status} message={message} compact />
        )}

        {lookupResult && lookupResult.found && lookupResult.word ? (
          <article className="dictionary-result-card">
            <header className="dictionary-result-header">
              <div>
                <p className="dictionary-result-direction">
                  <bdi>{lookupResult.sourceLanguage}</bdi>
                  <span aria-hidden="true">&rarr;</span>
                  <bdi>{lookupResult.targetLanguage}</bdi>
                </p>
                <h2 className="dictionary-word">{lookupResult.word.text}</h2>
                <p className="dictionary-normalized">
                  {t("dictionary.result.normalized", {
                    text: lookupResult.word.normalizedText,
                  })}
                </p>
              </div>
              <span
                className={
                  lookupResult.isCached
                    ? "result-badge is-cached"
                    : "result-badge is-new"
                }
              >
                {lookupResult.isCached
                  ? t("dictionary.result.cached")
                  : t("dictionary.result.new")}
              </span>
            </header>

            <section className="dictionary-meanings">
              <h3>{t("dictionary.result.meaningsTitle")}</h3>
              {lookupResult.senses.every((sense) => sense.translations.length === 0) && (
                <p className="dictionary-no-meanings">
                  {t("dictionary.result.noMeanings")}
                </p>
              )}
              {lookupResult.senses.flatMap((sense) =>
                sense.translations.map((translation) => (
                  <div className="dictionary-meaning-card" key={translation.id}>
                    <div className="dictionary-meaning-content">
                      <div className="dictionary-meaning-title">
                        <strong>{translation.translationText}</strong>
                        <span>{sense.partOfSpeechName ?? sense.partOfSpeechCode ?? ""}</span>
                      </div>
                      {sense.definitionText && <p>{sense.definitionText}</p>}
                      {translation.usageNote && <p>{translation.usageNote}</p>}
                    </div>
                    <button
                      type="button"
                      className="dictionary-save-action"
                      disabled={translation.isSaved}
                      onClick={() => void onSaveMeaning(translation)}
                    >
                      {translation.isSaved
                        ? t("common.states.saved")
                        : t("common.buttons.save")}
                    </button>
                  </div>
                )),
              )}
            </section>

          </article>
        ) : lookupResult ? (
          <article className="dictionary-result-card">
            <p className="dictionary-no-meanings">
              {t("dictionary.result.noMeanings")}
            </p>
          </article>
        ) : null}
      </div>
    </section>
  );
}
