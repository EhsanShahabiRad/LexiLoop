import type { LoadState } from "../../shared/appTypes";

type StatusMessageProps = {
  status: LoadState;
  message: string;
  compact?: boolean;
};

export function StatusMessage({ status, message, compact = false }: StatusMessageProps) {
  return (
    <div role={status === "error" ? "alert" : "status"} aria-live="polite"
      className={`status ${status}${compact ? " compact" : ""}`}>{message}</div>
  );
}
