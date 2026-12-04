export type ApiIdentity = { uid: string; token: string };

export class ApiError extends Error {
  readonly status: number;
  constructor(status: number, message: string) { super(message); this.status = status; }
}

export function createAuthenticatedTransport(
  identity: () => Promise<ApiIdentity>,
  currentUid: () => string | null,
  send: typeof fetch = fetch,
) {
  return async function request<T>(url: string, init?: RequestInit): Promise<T> {
    const startedAs = currentUid();
    if (!startedAs) throw new Error("auth.signInRequired");
    const session = await identity();
    const assertCurrent = () => {
      if (session.uid !== startedAs || currentUid() !== startedAs)
        throw new Error("auth.sessionChanged");
    };
    assertCurrent();
    const headers = new Headers(init?.headers);
    headers.set("Content-Type", "application/json");
    headers.set("Authorization", `Bearer ${session.token}`);
    const response = await send(url, { ...init, headers });
    assertCurrent();
    if (!response.ok) {
      let message = `${response.status} ${response.statusText}`;
      try {
        const payload = await response.json() as { error?: string; title?: string };
        message = payload.error || payload.title || message;
      } catch { /* Non-JSON error bodies use the safe HTTP fallback. */ }
      assertCurrent();
      throw new ApiError(response.status, message);
    }
    if (response.status === 204) return undefined as T;
    const value = await response.json() as T;
    assertCurrent();
    return value;
  };
}
