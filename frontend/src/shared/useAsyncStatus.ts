import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import type { LoadState } from "./appTypes";

export type AsyncRunner = <T>(action: () => Promise<T>, successMessage: string) => Promise<T | null>;

export function useAsyncStatus(initialMessage?: string) {
  const { t } = useTranslation();
  const [status, setStatus] = useState<LoadState>("idle");
  const [message, setMessage] = useState(initialMessage ?? t("status.ready"));
  const active = useRef(true);
  const sequence = useRef(0);
  useEffect(() => {
    active.current = true;
    return () => { active.current = false; sequence.current++; };
  }, []);
  const run = useCallback<AsyncRunner>(async (action, successMessage) => {
    const ticket = ++sequence.current;
    setStatus("loading");
    try {
      const result = await action();
      if (!active.current) return null;
      if (ticket === sequence.current) {
        setStatus("ready");
        setMessage(successMessage);
      }
      return result;
    } catch (error) {
      if (active.current && ticket === sequence.current) {
        setStatus("error");
        setMessage(error instanceof Error
          ? error.message.startsWith("auth.") ? t(error.message) : error.message
          : t("status.unexpectedError"));
      }
      return null;
    }
  }, [t]);
  return { status, message, setMessage, run };
}
