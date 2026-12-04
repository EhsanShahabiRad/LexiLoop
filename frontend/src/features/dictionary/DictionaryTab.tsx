import type { FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { DictionaryResolutionResultDto, SenseTranslationDto, UserLanguagePairDto } from "../../api/types";
import { StatusMessage } from "../../components/ui/StatusMessage";
import { EmptyState } from "../../components/ui/EmptyState";
import type { LoadState } from "../../shared/appTypes";
import type { RecentDictionarySearch } from "./recentSearches";
import { LexemeDetails } from "./LexemeDetails";

type Props = {
  pair: UserLanguagePairDto;
  lookupText: string;
  queryLanguage: string;
  lookupResult: DictionaryResolutionResultDto | null;
  hasLookupAttempted: boolean;
  recentSearches: RecentDictionarySearch[];
  historyUnavailable: boolean;
  status: LoadState;
  message: string;
  savedIds: Set<string>;
  savingIds: string[];
  canSave: boolean;
  onLookupTextChange: (value: string) => void;
  onQueryLanguageChange: (value: string) => void;
  onLookup: (event: FormEvent<HTMLFormElement>) => void | Promise<void>;
  onRecentSearch: (item: RecentDictionarySearch) => void | Promise<void>;
  onRemoveRecent: (item: RecentDictionarySearch) => void;
  onClearRecent: () => void;
  onSaveMeaning: (translation: SenseTranslationDto) => unknown;
};

export function DictionaryTab(props: Props) {
  const { t } = useTranslation();
  const result = props.lookupResult;
  return (
    <section className="tab-panel dictionary-view">
      <div className="dictionary-workspace">
        <header className="dictionary-hero">
          <h1>{t("dictionary.search.headline")}</h1>
          <form className="dictionary-search-form" onSubmit={props.onLookup}>
            <div className="search-input-row">
              <label className="query-language-field">{t("workspace.queryLanguage")}
                <select value={props.queryLanguage} onChange={event => props.onQueryLanguageChange(event.target.value)}>
                  {[props.pair.sourceLanguage, props.pair.targetLanguage].map(language =>
                    <option key={language.id} value={language.code}>{language.name}</option>)}
                </select>
              </label>
              <label className="dictionary-search-field">
                <span className="visually-hidden">{t("dictionary.search.textLabel")}</span>
                <input value={props.lookupText} maxLength={256} dir="auto"
                  onChange={event => props.onLookupTextChange(event.target.value)}
                  placeholder={t("dictionary.search.placeholder")} />
              </label>
              <button type="submit" disabled={!props.lookupText.trim()}>{t("dictionary.search.action")}</button>
            </div>
          </form>
        </header>
        <section className="dictionary-recents" aria-label={t("dictionary.recent.title")}>
          <div className="panel-title">
            <h2>{t("dictionary.recent.title")}</h2>
            {props.recentSearches.length > 0 && <button className="secondary-button" onClick={props.onClearRecent}>
              {t("workspace.clearHistory")}</button>}
          </div>
          <div className="recent-search-chips">
            {props.recentSearches.map(search => <div className="recent-chip-group" key={search.queryLanguage + ":" + search.text}>
              <button className="recent-search-chip" onClick={() => void props.onRecentSearch(search)}>
                <bdi>{search.text}</bdi> <small>{search.queryLanguage}</small>
              </button>
              <button className="secondary-button" aria-label={t("workspace.removeRecent", { text: search.text })}
                onClick={() => props.onRemoveRecent(search)}>&times;</button>
            </div>)}
          </div>
          {props.recentSearches.length === 0 && <p>{t("workspace.noHistory")}</p>}
          {props.historyUnavailable && <p role="status">{t("workspace.historyUnavailable")}</p>}
        </section>

        {props.hasLookupAttempted && <StatusMessage status={props.status}
          message={props.status === "loading" ? t("workspace.searching") : props.message} compact />}
        {!props.hasLookupAttempted && <EmptyState title={t("dictionary.empty.title")} description={t("dictionary.empty.description")} />}
        {result && result.matches.length === 0 && <EmptyState
          title={t(result.status === "unavailable" ? "workspace.searchUnavailable"
            : result.status === "invalid_input" ? "workspace.invalidSearch" : "workspace.notFound")}
          description={t("workspace.tryAnotherSearch")} />}
        {result?.matches.map(match => (
          <article className="dictionary-result-card" key={match.lexeme.id}>
            <header className="dictionary-result-header">
              <div>
                <p className="dictionary-result-direction"><bdi>{result.learningLanguage}</bdi> &rarr; <bdi>{result.referenceLanguage}</bdi></p>
                <h2 className="dictionary-word"><bdi>{match.word.text}</bdi></h2>
                <p>{match.lexeme.partOfSpeechName ?? match.lexeme.partOfSpeechCode}</p>
                {match.matchType === "inflected_form" && <p>{t("workspace.formOf", { text: match.matchedText, word: match.word.text })}</p>}
              </div>
            </header>
            <section className="dictionary-meanings">
              <h3>{t("dictionary.result.meaningsTitle")}</h3>
              {match.lexeme.senses.map((sense, index) => <section className="sense-group" key={sense.id}>
                {sense.definitionText && <p><strong>{index + 1}.</strong> <bdi>{sense.definitionText}</bdi></p>}
                {[sense.registerLabel, sense.domainLabel, sense.usageNote].filter(Boolean).map((text, i) => <small key={i}><bdi>{text}</bdi> </small>)}
                {sense.translations.map(translation => <div className="dictionary-meaning-card" key={translation.id}>
                  <div className="dictionary-meaning-content">
                    <strong><bdi>{translation.translationText}</bdi></strong>
                    {translation.usageNote && <p><bdi>{translation.usageNote}</bdi></p>}
                    {translation.registerLabel && <small><bdi>{translation.registerLabel}</bdi></small>}
                  </div>
                  <button disabled={!props.canSave || props.savedIds.has(translation.id) || props.savingIds.includes(translation.id)}
                    onClick={() => void props.onSaveMeaning(translation)}>
                    {props.savedIds.has(translation.id) ? t("common.states.saved") : t("common.buttons.save")}
                  </button>
                </div>)}
                {sense.examples.map(example => <blockquote key={example.id} dir="auto">
                  <p>{example.sourceSentence}</p>{example.translatedSentence && <p>{example.translatedSentence}</p>}
                </blockquote>)}
              </section>)}
            </section>
            <LexemeDetails lexeme={match.lexeme} />
          </article>
        ))}
      </div>
    </section>
  );
}
