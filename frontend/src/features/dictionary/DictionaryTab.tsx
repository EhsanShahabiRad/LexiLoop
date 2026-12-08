import type { DictionaryDetailsRequest } from "../../api/types";
import type { DetailState } from "./hooks/useDictionaryDetails";
import { DictionaryEntry, DictionaryWordHero } from "./DictionaryEntry";
import { useDictionaryAudio } from "./DictionaryAudio";
import type { DictionaryLearningActions } from "./DictionaryPresentationTypes";
import { useEffect, useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { DictionaryResolutionResultDto, UserLanguagePairDto } from "../../api/types";
import { StatusMessage } from "../../components/ui/StatusMessage";
import { EmptyState } from "../../components/ui/EmptyState";
import type { LoadState } from "../../shared/appTypes";
import type { RecentDictionarySearch } from "./recentSearches";

type Props = {
  pair: UserLanguagePairDto;
  actions: DictionaryLearningActions;
  onSearchWord: (text: string, language: string) => unknown;
  detailStates: Record<string, DetailState>;
  loadDetails: (request: DictionaryDetailsRequest) => unknown;
  moreStatus: string;
  loadMore: (result: DictionaryResolutionResultDto) => unknown;
  lookupText: string;
  queryLanguage: string;
  lookupResult: DictionaryResolutionResultDto | null;
  hasLookupAttempted: boolean;
  recentSearches: RecentDictionarySearch[];
  historyUnavailable: boolean;
  status: LoadState;
  message: string;
  onLookupTextChange: (value: string) => void;
  onQueryLanguageChange: (value: string) => void;
  onLookup: (event: FormEvent<HTMLFormElement>) => void | Promise<void>;
  onRecentSearch: (item: RecentDictionarySearch) => void | Promise<void>;
  onRemoveRecent: (item: RecentDictionarySearch) => void;
  onClearRecent: () => void;
  onBackToHome: () => void;
};

export function DictionaryTab(props: Props) {
  const { t } = useTranslation();
  const result = props.lookupResult;
  const first = result?.matches[0];
  const wasSearching = useRef(props.hasLookupAttempted);
  const top = useRef<HTMLDivElement>(null);
  const [scrolled, setScrolled] = useState(false);
  const [selected, setSelected] = useState<{ lexemeId: string; senseId: string; translationId: string } | null>(null);
  useEffect(() => { if (!result) setSelected(null); }, [result]);
  useEffect(() => {
    if (wasSearching.current && !props.hasLookupAttempted) {
      top.current?.scrollIntoView?.({ block: "start" });
      top.current?.querySelector("input")?.focus({ preventScroll: true });
    }
    wasSearching.current = props.hasLookupAttempted;
  }, [props.hasLookupAttempted]);
  const audio = useDictionaryAudio(props.pair.id + ":" + (result?.queryText ?? "") + ":" + (result?.queryLanguage ?? ""));
  useEffect(() => {
    const update = () => setScrolled(window.scrollY > 180);
    update(); window.addEventListener("scroll", update, { passive: true });
    const nav = document.querySelector(".app-nav");
    const measure = () => { if (top.current) {
      top.current.style.setProperty("--dictionary-nav-height", (nav?.getBoundingClientRect().height ?? 0) + "px");
    } };
    measure(); const observer = typeof ResizeObserver === "undefined" ? null : new ResizeObserver(measure);
    if (nav) observer?.observe(nav);
    return () => { window.removeEventListener("scroll", update); observer?.disconnect(); };
  }, []);
  return (
    <section className="tab-panel dictionary-view">
      <div className="dictionary-workspace" ref={top}>
        <header className="dictionary-hero dictionary-search-dock">
          {props.hasLookupAttempted && <button type="button" className="secondary-button dictionary-back-home" onClick={props.onBackToHome}>
            {t("dictionary.presentation.backToSearch")}</button>}
          {!first && <h1>{t("dictionary.search.headline")}</h1>}
          <form className="dictionary-search-form" aria-busy={props.status === "loading"} onSubmit={props.onLookup}>
            <div className="search-input-row">
              <label className="query-language-field"><span className="query-language-label">{t("workspace.queryLanguage")}</span>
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
        {first && result && <DictionaryWordHero match={first} referenceLanguage={result.referenceLanguage} audio={audio} />}
        {!props.hasLookupAttempted && <section className="dictionary-recents" aria-label={t("dictionary.recent.title")}>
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
        </section>}

        {props.hasLookupAttempted && <div className={props.status === "ready" ? "visually-hidden" : undefined}><StatusMessage status={props.status}
          message={props.status === "loading" ? t("dictionary.search.loading") : props.message} compact /></div>}
        {!props.hasLookupAttempted && <EmptyState title={t("dictionary.empty.title")} description={t("dictionary.empty.description")} />}
        {result && result.matches.length === 0 && <EmptyState
          title={t(result.status === "unavailable" ? "workspace.searchUnavailable"
            : result.status === "invalid_input" ? "workspace.invalidSearch" : "workspace.notFound")}
          description={t("workspace.tryAnotherSearch")} />}
        {result?.matches.map((match, index) => <DictionaryEntry
          key={JSON.stringify([result.queryText, result.queryLanguage, result.learningLanguage, result.referenceLanguage, match.lexeme.id])}
          match={match} referenceLanguage={result.referenceLanguage} showHero={index > 0}
          selectedSenseId={selected?.lexemeId === match.lexeme.id ? selected.senseId : null}
          selectedTranslationId={selected?.lexemeId === match.lexeme.id ? selected.translationId : null}
          onSelectSense={(senseId, translationId) => setSelected({ lexemeId: match.lexeme.id, senseId, translationId })}
          states={props.detailStates} load={props.loadDetails} audio={audio} actions={props.actions} onSearchWord={props.onSearchWord} />)}
        {result?.corePage && <div className="dictionary-continuation">
          {result.corePage.coverageStatus === "limited" && <p role="status">{t("dictionary.lazy.limited")}</p>}
          {(result.corePage.hasMore || result.corePage.coverageStatus === "pending") && <button
            disabled={props.moreStatus === "loading"} onClick={() => void props.loadMore(result)}>
            {t(result.corePage.coverageStatus === "pending" ? "dictionary.lazy.checkProgress" : "dictionary.lazy.more")}
          </button>}
          {props.moreStatus === "loading" && <p role="status">{t("dictionary.lazy.loading")}</p>}
          {props.moreStatus === "unavailable" && <p role="alert">{t("dictionary.lazy.moreUnavailable")}</p>}
          {(props.moreStatus === "needs_review" || result.corePage.reasonCode === "pending_review" || result.corePage.reasonCode === "correction_required")
            && <p role="status">{t("dictionary.lazy.moreNeedsReview")}</p>}
          {props.moreStatus === "idle" && result.corePage.reasonCode
            && !["pending_review", "correction_required"].includes(result.corePage.reasonCode)
            && result.corePage.coverageStatus !== "limited" && <p role="status">{t("dictionary.lazy.moreUnavailable")}</p>}
        </div>}

        {scrolled && <button className="dictionary-back-top" aria-label={t("dictionary.presentation.backToTop")}
          onClick={() => window.scrollTo({ top: 0, behavior: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? "auto" : "smooth" })}>↑</button>}
      </div>
    </section>
  );
}
