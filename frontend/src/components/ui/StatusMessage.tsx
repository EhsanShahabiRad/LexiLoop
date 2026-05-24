import type { LoadState } from "../../shared/appTypes";

type StatusMessageProps = {
  status: LoadState;
  message: string;
};

export function StatusMessage({ status, message }: StatusMessageProps) {
  return <div className={`status ${status}`}>{message}</div>;
}
