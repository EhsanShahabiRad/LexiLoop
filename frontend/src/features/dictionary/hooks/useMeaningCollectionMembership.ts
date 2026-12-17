import { useCallback, useEffect, useRef, useState } from "react";
import type { CollectionItemDto } from "../../../api/types";

type Membership = { status: "loading" | "ready" | "error"; item: CollectionItemDto | null };

export function useMeaningCollectionMembership(translationId: string,
  readItems: (collectionId: string) => Promise<CollectionItemDto[]>) {
  const [entries, setEntries] = useState<Record<string, Membership>>({});
  const alive = useRef(true);
  const tickets = useRef(new Map<string, number>());
  useEffect(() => {
    alive.current = true;
    return () => { alive.current = false; tickets.current.forEach((value, key) => tickets.current.set(key, value + 1)); };
  }, []);
  const load = useCallback(async (collectionId: string) => {
    if (!alive.current) return "unavailable" as const;
    const ticket = (tickets.current.get(collectionId) ?? 0) + 1;
    tickets.current.set(collectionId, ticket);
    setEntries(current => ({ ...current, [collectionId]: { status: "loading", item: current[collectionId]?.item ?? null } }));
    try {
      const items = await readItems(collectionId);
      if (!alive.current || tickets.current.get(collectionId) !== ticket) return "unavailable" as const;
      setEntries(current => ({ ...current, [collectionId]: { status: "ready",
        item: items.find(item => item.senseTranslationId === translationId) ?? null } }));
      return items.some(item => item.senseTranslationId === translationId) ? "present" as const : "absent" as const;
    } catch {
      if (alive.current && tickets.current.get(collectionId) === ticket)
        setEntries(current => ({ ...current, [collectionId]: { status: "error", item: current[collectionId]?.item ?? null } }));
      return "unavailable" as const;
    }
  }, [readItems, translationId]);
  function removed(collectionId: string) {
    tickets.current.set(collectionId, (tickets.current.get(collectionId) ?? 0) + 1);
    if (alive.current) setEntries(current => ({ ...current, [collectionId]: { status: "ready", item: null } }));
  }
  return { entries, load, removed };
}
