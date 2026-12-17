import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import type { ApiClient } from "../../api/client";
import type { LeitnerDeckDto, UserLanguagePairDto } from "../../api/types";
import { ApiError } from "../../api/transport";
import { EmptyState } from "../../components/ui/EmptyState";
import { StatusMessage } from "../../components/ui/StatusMessage";
import { DictionaryAudioButton, useDictionaryAudio } from "../dictionary/DictionaryAudio";
import { useReviewPronunciation } from "./useReviewPronunciation";

export function ReviewTab({ pair, client, onMembershipChange }: {
  pair: UserLanguagePairDto; client: ApiClient; onMembershipChange?: () => Promise<unknown>;
}) {
  const { t } = useTranslation();
  const [deck, setDeck] = useState<LeitnerDeckDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [submitting, setSubmitting] = useState(false);
  const [removing, setRemoving] = useState(false);
  const [confirmRemoval, setConfirmRemoval] = useState(false);
  const [error, setError] = useState("");
  const [revealed, setRevealed] = useState(false);
  const [completed, setCompleted] = useState(0);
  const ticket = useRef(0);
  const alive = useRef(false);
  const pending = useRef(false);
  const request = useRef<AbortController | null>(null);
  const answer = useRef<HTMLDivElement>(null);

  const load = useCallback(async () => {
    const mine = ++ticket.current;
    request.current?.abort();
    const abort = new AbortController(); request.current = abort;
    setLoading(true); setError(""); setRevealed(false); setConfirmRemoval(false); setDeck(null);
    try {
      const result = await client.getLeitnerDeck(pair.id, abort.signal);
      if (alive.current && mine === ticket.current) setDeck(result);
    } catch {
      if (alive.current && mine === ticket.current) setError("review.loadError");
    } finally {
      if (alive.current && mine === ticket.current) setLoading(false);
    }
  }, [client, pair.id]);

  useEffect(() => {
    alive.current = true; void load();
    return () => { alive.current = false; ticket.current++; request.current?.abort(); };
  }, [load]);
  useEffect(() => { if (revealed) answer.current?.focus(); }, [revealed]);

  async function submit(wasCorrect: boolean) {
    const card = deck?.cards[0];
    if (!card || !revealed || pending.current || loading || error || confirmRemoval) return;
    pending.current = true; setSubmitting(true); setError("");
    const mine = ticket.current;
    const abort = new AbortController(); request.current = abort;
    try {
      await client.submitLeitnerReview(card.userMeaningId, {
        languagePairId: pair.id, expectedReviewCount: card.reviewCount, wasCorrect,
      }, abort.signal);
      if (!alive.current || mine !== ticket.current) return;
      setCompleted(value => value + 1);
      await load();
    } catch (failure) {
      if (alive.current && mine === ticket.current)
        setError(failure instanceof ApiError && failure.status === 409 ? "review.conflict" : "review.submitError");
    } finally {
      pending.current = false;
      if (alive.current) setSubmitting(false);
    }
  }

  async function removeCurrentCard() {
    const card = deck?.cards[0];
    if (!card || pending.current || loading || error) return;
    pending.current = true; setRemoving(true);
    const mine = ticket.current;
    try {
      const collections = await client.getCollections(pair.id);
      if (!alive.current || mine !== ticket.current) return;
      const leitner = collections.find(item => item.languagePairId === pair.id && item.isSystem
        && (item.kind === 2 || String(item.kind).toLowerCase() === "leitner"));
      if (!leitner) throw new Error("Leitner unavailable");
      await client.removeCollectionItem(leitner.id, card.userMeaningId);
      if (alive.current && mine === ticket.current) {
        await onMembershipChange?.();
        if (alive.current && mine === ticket.current) await load();
      }
    } catch {
      if (alive.current && mine === ticket.current) setError("review.removeError");
    } finally {
      pending.current = false;
      if (alive.current) setRemoving(false);
    }
  }

  const card = deck?.cards[0];
  const pronunciation = useReviewPronunciation(card, pair, client);
  const audio = useDictionaryAudio(pair.id + ":" + (card?.userMeaningId ?? ""));
  const mutating = submitting || removing;
  const attempts = (deck?.correctCount ?? 0) + (deck?.incorrectCount ?? 0);
  return <section className="tab-panel review-view" aria-label={t("review.title")}>
    <div className="panel primary-panel">
      <div className="panel-title"><h2>{t("review.title")}</h2>
        <button className="secondary-button" disabled={loading || mutating} onClick={() => void load()}>{t("review.reload")}</button>
      </div>
      {loading && <StatusMessage status="loading" message={t("review.loading")} compact />}
      {submitting && <StatusMessage status="loading" message={t("review.submitting")} compact />}
      {removing && <StatusMessage status="loading" message={t("review.removing")} compact />}
      {error && <StatusMessage status="error" message={t(error)} compact />}
      {deck && <>
        <ol className="review-boxes" aria-label={t("review.boxes")}>
          {deck.boxes.map(box => <li key={box.box} aria-label={t("review.boxCount", { box: box.box, count: box.count })}
            aria-current={card?.leitnerBox === box.box ? "step" : undefined}>
            <div className="review-box-icon" aria-hidden="true">
              <svg viewBox="0 0 64 64"><path d="M8 23 16 9h32l8 14v32H8zM8 23h14v9h20v-9h14M22 23h20" /></svg>
              <span className="review-box-number">{box.box}</span>
              <span className="review-box-badge">{box.count}</span>
            </div>
            <svg className="review-box-marker" viewBox="0 0 24 12" aria-hidden="true"><path d="M0 12 12 0l12 12z" /></svg>
          </li>)}
        </ol>
        {card ? <>
          <article className="review-card" aria-label={t("review.card")} aria-busy={mutating}>
            <header className="review-card-toolbar">
              <DictionaryAudioButton id={"review:" + card.userMeaningId} label={card.wordText}
                url={pronunciation?.audioUrl} audio={audio} />
              <span className="review-card-position" dir="ltr"
                aria-label={t("review.position", { current: completed + 1, total: completed + deck.dueCount })}>
                {completed + 1} / {completed + deck.dueCount}
              </span>
              <button type="button" className="review-remove-button secondary-button" aria-label={t("review.remove")}
                title={t("review.remove")} disabled={mutating || !!error} onClick={() => setConfirmRemoval(true)}>
                <svg viewBox="0 0 24 24" width="22" height="22" aria-hidden="true"><path d="M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7M14 10v7" fill="none" stroke="currentColor" strokeWidth="1.7" /></svg>
              </button>
            </header>
            {confirmRemoval && <div className="review-remove-confirm" role="group" aria-label={t("review.confirmRemove")}>
              <p>{t("review.confirmRemove")}</p>
              <button className="danger" disabled={mutating || !!error} onClick={() => void removeCurrentCard()}>{t("common.buttons.remove")}</button>
              <button className="secondary-button" disabled={mutating} onClick={() => setConfirmRemoval(false)}>{t("common.buttons.cancel")}</button>
            </div>}
            <div className="review-card-body">
              <h3 lang={pair.sourceLanguage.code}><bdi>{card.wordText}</bdi></h3>
              {pronunciation?.ipa && <p className="review-card-ipa" dir="ltr">{pronunciation.ipa}</p>}
              {!revealed ? <button className="review-reveal-button" onClick={() => setRevealed(true)} disabled={mutating || !!error || confirmRemoval}>{t("review.reveal")}</button> :
                <div className="review-answer" ref={answer} tabIndex={-1} lang={pair.targetLanguage.code}>
                  <strong><bdi>{card.translationText}</bdi></strong>
                  {card.referenceDefinition && <p><bdi>{card.referenceDefinition}</bdi></p>}
                </div>
              }
            </div>
            {card.partOfSpeechName && <footer className="review-card-pos"><bdi>{card.partOfSpeechName}</bdi></footer>}
          </article>
          {revealed && <div className="review-actions">
            <button className="secondary-button" disabled={mutating || !!error || confirmRemoval} onClick={() => void submit(false)}>{t("review.again")}</button>
            <button disabled={mutating || !!error || confirmRemoval} onClick={() => void submit(true)}>{t("review.remembered")}</button>
          </div>}
        </> : <EmptyState title={t(!deck.totalCount ? "review.empty" : completed ? "review.complete" : "review.caughtUp")}
          description={t(!deck.totalCount ? "review.emptyDescription" : completed ? "review.completeDescription" : "review.caughtUpDescription")} />}
        <details className="review-statistics"><summary>{t("review.progress")}</summary><dl className="review-progress">
          <div><dt>{t("review.total")}</dt><dd>{deck.totalCount}</dd></div>
          <div><dt>{t("review.due")}</dt><dd>{deck.dueCount}</dd></div>
          <div><dt>{t("review.reviewed")}</dt><dd>{deck.reviewedCount}</dd></div>
          <div><dt>{t("review.accuracy")}</dt><dd>{attempts ? Math.round(deck.correctCount / attempts * 100) + "%" : t("review.noAccuracy")}</dd></div>
        </dl></details>
      </>}
      {completed > 0 && <p role="status">{t("review.session", { count: completed })}</p>}
    </div>
  </section>;
}
