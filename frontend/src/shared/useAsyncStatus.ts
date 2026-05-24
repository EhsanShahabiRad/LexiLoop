import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import type { LoadState } from "./appTypes";

export type AsyncRunner = <T>(
  action: () => Promise<T>,
  successMessage: string,
) => Promise<T | null>;

export function useAsyncStatus(initialMessage?: string) {
  const { t } = useTranslation();
  const [status, setStatus] = useState<LoadState>("idle");
  const [message, setMessage] = useState(initialMessage ?? t("status.ready"));

  const run = useCallback<AsyncRunner>(async (action, successMessage) => {
    try {
      setStatus("loading");
      const result = await action();
      setStatus("ready");
      setMessage(successMessage);
      return result;
    } catch (error) {
      setStatus("error");
      setMessage(error instanceof Error ? error.message : t("status.unexpectedError"));
      return null;
    }
  }, [t]);

  return {
    status,
    message,
    setMessage,
    run,
  };
}
