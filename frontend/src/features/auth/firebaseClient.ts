import { initializeApp, getApp, getApps } from "firebase/app";
import { getAuth, GoogleAuthProvider, signInWithPopup, signOut } from "firebase/auth";

export function firebaseAuth() {
  const values = {
    apiKey: import.meta.env.VITE_FIREBASE_API_KEY,
    authDomain: import.meta.env.VITE_FIREBASE_AUTH_DOMAIN,
    projectId: import.meta.env.VITE_FIREBASE_PROJECT_ID,
    appId: import.meta.env.VITE_FIREBASE_APP_ID,
  };
  if (Object.values(values).some((value) => typeof value !== "string" || !value.trim()))
    throw new Error("auth.configurationError");
  const app = getApps().length ? getApp() : initializeApp(values);
  return getAuth(app);
}

export async function apiIdentity() {
  const user = firebaseAuth().currentUser;
  if (!user) throw new Error("auth.signInRequired");
  const token = await user.getIdToken();
  return { uid: user.uid, token };
}

export function currentIdentityId() {
  return firebaseAuth().currentUser?.uid ?? null;
}

export function googleSignIn() {
  const provider = new GoogleAuthProvider();
  provider.setCustomParameters({ prompt: "select_account" });
  return signInWithPopup(firebaseAuth(), provider);
}

export function googleSignOut() {
  return signOut(firebaseAuth());
}
