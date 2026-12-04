import { useEffect, useRef, useState } from "react";
import { onAuthStateChanged } from "firebase/auth";
import { api } from "../../api/client";
import { ApiError } from "../../api/transport";
import { firebaseAuth, googleSignIn, googleSignOut } from "./firebaseClient";
import type { SessionUser } from "../../api/types";
export type { SessionUser } from "../../api/types";

type Session = { phase: "checking" | "signedOut" | "ready" | "error"; uid: string | null; user: SessionUser | null };

export function useAuthSession() {
  const [session, setSession] = useState<Session>({ phase: "checking", uid: null, user: null });
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [retry, setRetry] = useState(0);
  const generation = useRef(0);

  useEffect(() => {
    const ticket = ++generation.current;
    try {
      return onAuthStateChanged(firebaseAuth(), (user) => {
        const revision = ++generation.current;
        setError("");
        setSession({ phase: user ? "checking" : "signedOut", uid: user?.uid ?? null, user: null });
        if (!user) return;
        void api.synchronizeSession().then((local) => {
          if (generation.current === revision)
            setSession({ phase: "ready", uid: user.uid, user: local });
        }).catch((failure: unknown) => {
          if (generation.current !== revision) return;
          setError(failure instanceof ApiError && failure.status === 409 ? "auth.accountConflict"
            : failure instanceof ApiError && failure.status === 401 ? "auth.sessionRejected"
            : "auth.connectionError");
          setSession({ phase: "error", uid: user.uid, user: null });
        });
      }, () => {
        ++generation.current;
        setError("auth.connectionError");
        setSession({ phase: "error", uid: null, user: null });
      });
    } catch {
      if (generation.current === ticket) {
        setError("auth.configurationError");
        setSession({ phase: "error", uid: null, user: null });
      }
    }
    // The effect cleanup below invalidates callbacks during StrictMode remounts.
  }, [retry]);

  useEffect(() => () => { ++generation.current; }, []);

  async function signIn() {
    setBusy(true); setError("");
    try { await googleSignIn(); }
    catch (failure) {
      const code = (failure as { code?: string }).code;
      if (code !== "auth/popup-closed-by-user" && code !== "auth/cancelled-popup-request")
        setError(code === "auth/popup-blocked" ? "auth.popupBlocked" : "auth.signInFailed");
    } finally { setBusy(false); }
  }

  async function signOut() {
    setBusy(true); setError("");
    try {
      ++generation.current;
      setSession((current) => ({ ...current, phase: "checking", user: null }));
      await googleSignOut();
    } catch {
      setError("auth.signOutFailed");
      setRetry((current) => current + 1);
    } finally { setBusy(false); }
  }

  return { ...session, error, busy, signIn, signOut, retry: () => setRetry((current) => current + 1) };
}
