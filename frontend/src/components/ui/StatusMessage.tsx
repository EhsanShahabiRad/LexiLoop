import type { LoadState } from "../../shared/appTypes";

type StatusMessageProps = {
  status: LoadState;
  message: string;
  compact?: boolean;
};

export function StatusMessage({ status, message, compact = false }: StatusMessageProps) {
  return (
    <div className={`status ${status}${compact ? " compact" : ""}`}>{message}</div>
  );
}
