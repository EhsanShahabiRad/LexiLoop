import { useEffect, useRef, useState, type Dispatch, type MutableRefObject, type SetStateAction } from "react";
import type { ApiClient } from "../../../api/client";
import { ApiError } from "../../../api/transport";
import type { DictionaryDetailsRequest, DictionaryDetailsResult, DictionaryResolutionResultDto } from "../../../api/types";

export type DetailState = { status: string; result?: DictionaryDetailsResult };
export const detailsKey = (request: DictionaryDetailsRequest) =>
  JSON.stringify([request.wordLexemeId, request.wordSenseId, request.referenceLanguage, request.component, request.selector]);

function delay(signal: AbortSignal) {
  return new Promise<void>((resolve, reject) => {
    const abort = () => { clearTimeout(timer); reject(new DOMException("Aborted", "AbortError")); };
    const timer = setTimeout(() => { signal.removeEventListener("abort", abort); resolve(); }, 750);
    signal.addEventListener("abort", abort, { once: true });
    if (signal.aborted) abort();
  });
}

export function useDictionaryDetails(client: ApiClient, epoch: MutableRefObject<number>,
  setResult: Dispatch<SetStateAction<DictionaryResolutionResultDto | null>>) {
  const [detailStates, setStates] = useState<Record<string, DetailState>>({});
  const [moreStatus, setMoreStatus] = useState("idle");
  const active = useRef(new Map<string, AbortController>());
  useEffect(() => () => { for (const controller of active.current.values()) controller.abort(); }, []);
  function resetDetails() {
    for (const controller of active.current.values()) controller.abort();
    active.current.clear(); setStates({}); setMoreStatus("idle");
  }
  async function loadDetails(request: DictionaryDetailsRequest) {
    const key = detailsKey(request);
    if (active.current.has(key) || detailStates[key]?.status === "ready") return;
    const controller = new AbortController(); active.current.set(key, controller);
    const ticket = epoch.current;
    const current = () => ticket === epoch.current && !controller.signal.aborted;
    const show = (value: DetailState) => { if (current()) setStates(previous => ({ ...previous, [key]: value })); };
    show({ status: "loading" });
    try {
      let result = await client.requestDictionaryDetails(request, controller.signal);
      const deadline = Date.now() + 65_000;
      while (current() && result.status === "pending" && result.requestId && Date.now() < deadline) {
        show({ status: "pending", result });
        await delay(controller.signal);
        result = await client.readDictionaryDetails(result.requestId, controller.signal);
      }
      if (!current()) return;
      if (result.wordLexemeId !== request.wordLexemeId || result.wordSenseId !== request.wordSenseId
        || result.component !== request.component) throw new Error("Invalid detail ownership");
      const patch = result.match;
      if (patch && (patch.lexeme.id !== request.wordLexemeId
        || request.wordSenseId && (patch.lexeme.senses.length !== 1 || patch.lexeme.senses[0].id !== request.wordSenseId)
        || patch.lexeme.senses.some(s => s.translations.some(t => t.targetLanguageCode !== request.referenceLanguage
            || t.referenceDefinition && t.referenceDefinition.languageCode !== request.referenceLanguage)
          || s.referenceDefinition && s.referenceDefinition.languageCode !== request.referenceLanguage)))
        throw new Error("Invalid detail scope");
      if (patch) setResult(previous => {
        if (!previous || !current() || patch.word.languageCode !== previous.learningLanguage
          || previous.referenceLanguage !== request.referenceLanguage) return previous;
        return { ...previous, matches: previous.matches.map(match => {
          if (match.lexeme.id !== patch.lexeme.id) return match;
          const union = <T extends { id: string }>(old: T[], next: T[]) =>
            [...old.filter(item => !next.some(candidate => candidate.id === item.id)), ...next];
          return { ...match, lexeme: { ...match.lexeme,
            senses: match.lexeme.senses.map(s => patch.lexeme.senses.find(n => n.id === s.id) ?? s),
            forms: union(match.lexeme.forms, patch.lexeme.forms),
            grammarProfiles: union(match.lexeme.grammarProfiles, patch.lexeme.grammarProfiles),
            pronunciations: union(match.lexeme.pronunciations, patch.lexeme.pronunciations),
            lexicalRelations: union(match.lexeme.lexicalRelations ?? [], patch.lexeme.lexicalRelations ?? []),
            componentStates: [...(match.lexeme.componentStates ?? []).filter(old => !(patch.lexeme.componentStates ?? []).some(next =>
              old.componentType === next.componentType && old.wordSenseId === next.wordSenseId && old.referenceLanguage === next.referenceLanguage)),
              ...(patch.lexeme.componentStates ?? [])],
          } };
        }) };
      });
      const sense = request.component === "sense_details"
        ? patch?.lexeme.senses.find(s => s.id === request.wordSenseId) : undefined;
      const definitionReady = !!sense?.translations.length && sense.translations.every(t => t.referenceDefinitionStatus === "ready"
        && t.referenceDefinition?.languageCode === request.referenceLanguage);
      const definitionStatus = sense?.translations.find(t => t.referenceDefinitionStatus === "needs_review")?.referenceDefinitionStatus
        ?? sense?.translations.find(t => t.referenceDefinitionStatus === "pending" || t.referenceDefinitionStatus === "unavailable")?.referenceDefinitionStatus;
      const incompleteStatus = definitionStatus === "pending" || definitionStatus === "needs_review" || definitionStatus === "unavailable"
        ? definitionStatus : "partial";
      const status = result.status === "ready" && request.component === "sense_details" && !definitionReady
        ? incompleteStatus : result.status;
      show({ status, result });
    } catch (error) {
      if (current()) show({ status: error instanceof ApiError && error.status === 409 ? "needs_review" : "unavailable" });
    } finally { if (active.current.get(key) === controller) active.current.delete(key); }
  }
  async function loadMore(result: DictionaryResolutionResultDto) {
    const page = result.corePage;
    if (!page || !(page.hasMore || page.coverageStatus === "pending") || active.current.has("__core__")) return;
    const controller = new AbortController(); active.current.set("__core__", controller);
    const ticket = epoch.current;
    const current = () => ticket === epoch.current && !controller.signal.aborted;
    setMoreStatus("loading");
    try {
      let next = page.coverageStatus === "pending" ? await client.readDictionaryCore(page.operationId, controller.signal) : await client.continueDictionaryCore({
        operationId: page.operationId, membershipRevision: page.membershipRevision, pageNumber: page.nextPageNumber,
      }, controller.signal);
      const deadline = Date.now() + 65_000;
      while (current() && next.corePage?.coverageStatus === "pending" && Date.now() < deadline) {
        await delay(controller.signal);
        next = await client.readDictionaryCore(page.operationId, controller.signal);
      }
      if (!current()) return;
      if (next.queryText !== result.queryText || next.queryLanguage !== result.queryLanguage
        || next.learningLanguage !== result.learningLanguage || next.referenceLanguage !== result.referenceLanguage)
        throw new Error("Invalid continuation scope");
      if (next.corePage && next.corePage.operationId !== page.operationId
        || next.status !== "resolved" && next.corePage?.coverageStatus !== "pending"
        || next.status === "resolved" && next.matches.length === 0)
        throw new Error("Unavailable continuation");
      const invalid = new Set<string>();
      const sameCore = (old: typeof next.matches[number]["lexeme"]["senses"][number],
        incoming: typeof old) => old.definitionText === incoming.definitionText
        && old.registerLabel === incoming.registerLabel && old.domainLabel === incoming.domainLabel
        && JSON.stringify(old.translations.map(t => [t.id, t.translationText, t.registerLabel]))
          === JSON.stringify(incoming.translations.map(t => [t.id, t.translationText, t.registerLabel]));
      for (const match of next.matches) {
        const old = result.matches.find(m => m.lexeme.id === match.lexeme.id);
        for (const sense of match.lexeme.senses) {
          const previous = old?.lexeme.senses.find(s => s.id === sense.id);
          if (previous && !sameCore(previous, sense)) invalid.add(sense.id);
        }
      }
      setStates(previous => Object.fromEntries(Object.entries(previous).filter(([key]) => {
        const identity = JSON.parse(key) as [string, string | null];
        return !identity[1] || !invalid.has(identity[1]);
      })));
      setResult(previous => {
        if (!previous || !current()) return previous;
        const union = <T extends { id: string }>(old: T[], incoming: T[]) =>
          [...old.filter(item => !incoming.some(candidate => candidate.id === item.id)), ...incoming];
        const matches = previous.matches.map(old => {
          const match = next.matches.find(m => m.lexeme.id === old.lexeme.id);
          if (!match) return old;
          return { ...match, lexeme: { ...match.lexeme,
            forms: union(old.lexeme.forms, match.lexeme.forms),
            grammarProfiles: old.lexeme.grammarProfiles, pronunciations: old.lexeme.pronunciations,
            lexicalRelations: old.lexeme.lexicalRelations,
            senses: union(old.lexeme.senses, match.lexeme.senses.map(sense => {
              const stored = old.lexeme.senses.find(s => s.id === sense.id);
              return stored && sameCore(stored, sense) ? { ...stored,
                translations: sense.translations.map(translation => {
                  const cached = stored.translations.find(t => t.id === translation.id);
                  return { ...(cached ?? translation), referenceDefinition: translation.referenceDefinition === undefined ? cached?.referenceDefinition : translation.referenceDefinition,
                    referenceDefinitionStatus: translation.referenceDefinitionStatus ?? cached?.referenceDefinitionStatus };
                }),
                referenceDefinition: sense.referenceDefinition === undefined ? stored.referenceDefinition : sense.referenceDefinition,
                referenceDefinitionStatus: sense.referenceDefinitionStatus ?? stored.referenceDefinitionStatus,
              } : sense;
            })),
          } };
        });
        matches.push(...next.matches.filter(match => !previous.matches.some(old => old.lexeme.id === match.lexeme.id)));
        return { ...next, status: matches.length > 0 ? "resolved" : next.status, matches };
      });
      setMoreStatus(next.corePage?.coverageStatus === "pending" ? "pending"
        : next.corePage?.reasonCode && next.corePage.coverageStatus !== "limited"
          ? ["pending_review", "correction_required"].includes(next.corePage.reasonCode) ? "needs_review" : "unavailable"
          : "ready");
    } catch { if (current()) setMoreStatus("unavailable"); }
    finally { if (active.current.get("__core__") === controller) active.current.delete("__core__"); }
  }
  return { detailStates, moreStatus, loadDetails, loadMore, resetDetails };
}
