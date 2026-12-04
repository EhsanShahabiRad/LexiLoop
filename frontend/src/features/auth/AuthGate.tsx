import { useTranslation } from "react-i18next";
import { ThemeControls } from "../../components/navigation/ThemeControls";
import { UiLanguageSwitcher } from "../../components/navigation/UiLanguageSwitcher";
import App from "../../App";
import { useAuthSession } from "./useAuthSession";

export function AuthGate() {
  const session = useAuthSession();
  const { t } = useTranslation();
  if (session.phase === "ready" && session.user && session.uid)
    return <App key={session.uid} user={session.user} onSignOut={() => { void session.signOut(); }} />;
  return (
    <div className="app-frame">
      <nav className="app-nav" aria-label={t("nav.ariaLabel")}>
        <div className="brand-mark"><img className="brand-logo" src="/brand/lexiloop-logo.png" alt="LexiLoop" /></div>
        <div className="nav-actions"><UiLanguageSwitcher /><ThemeControls /></div>
      </nav>
      <main className="auth-container">
        <section className="auth-card" aria-busy={session.phase === "checking" || session.busy}>
          <h1>{t("auth.title")}</h1>
          <p>{t("auth.description")}</p>
          {session.phase === "checking" ? <p role="status">{t("auth.checking")}</p>
            : <button type="button" disabled={session.busy} onClick={() => { void session.signIn(); }}>{t("auth.signIn")}</button>}
          {session.error && <p role="alert">{t(session.error)}</p>}
          {session.phase === "error" && <button type="button" disabled={session.busy} onClick={session.retry}>{t("auth.retry")}</button>}
          {session.uid && session.phase === "error" &&
            <button type="button" disabled={session.busy} onClick={() => { void session.signOut(); }}>{t("auth.signOut")}</button>}
        </section>
      </main>
    </div>
  );
}
