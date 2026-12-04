import { useTranslation } from "react-i18next";
import type { SessionUser, UserLanguagePairDto } from "../../api/types";
import { ThemeControls } from "../../components/navigation/ThemeControls";
import { UiLanguageSwitcher } from "../../components/navigation/UiLanguageSwitcher";

export function ProfileTab({ user, pair, onSignOut, onChoosePair }: {
  user: SessionUser; pair: UserLanguagePairDto | null; onSignOut: () => void; onChoosePair: () => void;
}) {
  const { t } = useTranslation();
  return <section className="tab-panel profile-view">
    <article className="panel profile-card">
      <div className="profile-identity">
        <span className="profile-avatar" aria-hidden="true">{(user.displayName || user.email).slice(0, 1).toLocaleUpperCase()}</span>
        <div><h1><bdi>{user.displayName || user.email}</bdi></h1><p><bdi>{user.email}</bdi></p></div>
      </div>
      <p>{t(user.isEmailVerified ? "workspace.emailVerified" : "workspace.emailUnverified")}</p>
      <p>{t("workspace.googleManaged")}</p>
      <button className="danger" onClick={onSignOut}>{t("auth.signOut")}</button>
    </article>
    <article className="panel">
      <h2>{t("workspace.preferences")}</h2>
      <UiLanguageSwitcher /><ThemeControls />
      <h3>{t("workspace.learningPair")}</h3>
      <p>{pair ? <><bdi>{pair.sourceLanguage.name}</bdi> &rarr; <bdi>{pair.targetLanguage.name}</bdi></> : t("languagePair.selectPair")}</p>
      <button onClick={onChoosePair}>{t("workspace.changePair")}</button>
      <p>{t("workspace.preferencesHint")}</p>
    </article>
  </section>;
}
