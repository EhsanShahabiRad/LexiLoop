import { useCallback, useState } from "react";
import type { LoadState } from "./appTypes";

export type AsyncRunner = <T>(
  action: () => Promise<T>,
  successMessage: string,
) => Promise<T | null>;

export function useAsyncStatus(initialMessage = "Ready") {
  const [status, setStatus] = useState<LoadState>("idle");
  const [message, setMessage] = useState(initialMessage);

  const run = useCallback<AsyncRunner>(async (action, successMessage) => {
    try {
      setStatus("loading");
      const result = await action();
      setStatus("ready");
      setMessage(successMessage);
      return result;
    } catch (error) {
      setStatus("error");
      setMessage(error instanceof Error ? error.message : "Unexpected error");
      return null;
    }
  }, []);

  return {
    status,
    message,
    setMessage,
    run,
  };
}
