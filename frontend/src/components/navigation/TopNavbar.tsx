import { useRef, useState, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { LanguageDto, UserLanguagePairDto } from "../../api/types";
import { LanguagePairSelector } from "../../features/languagePairs/LanguagePairSelector";
import { ThemeControls } from "./ThemeControls";
import { UiLanguageSwitcher } from "./UiLanguageSwitcher";

type TopNavbarProps = {
  languages: LanguageDto[];
  selectedPair: UserLanguagePairDto | null;
  pairSelectorOpen: boolean;
  draftSourceLanguageId: string;
  draftTargetLanguageId: string;
  pairSelectorMessage: string;
  isPairSelectorInvalid: boolean;
  profileActionLabel: string;
  onSignOut: () => void;
  onTogglePairSelector: () => void;
  onSubmitPairSelector: (event: FormEvent<HTMLFormElement>) => void | Promise<void>;
  onDraftSourceChange: (languageId: string) => void;
  onDraftTargetChange: (languageId: string) => void;
  onClosePairSelector: () => void;
  onProfileClick: () => void;
};

export function TopNavbar({
  languages,
  selectedPair,
  pairSelectorOpen,
  draftSourceLanguageId,
  draftTargetLanguageId,
  pairSelectorMessage,
  isPairSelectorInvalid,
  profileActionLabel,
  onSignOut,
  onTogglePairSelector,
  onSubmitPairSelector,
  onDraftSourceChange,
  onDraftTargetChange,
  onClosePairSelector,
  onProfileClick,
}: TopNavbarProps) {
  const { t } = useTranslation();
  const [settingsOpen, setSettingsOpen] = useState(false);
  const settingsButton = useRef<HTMLButtonElement>(null);

  return (
    <nav className="app-nav" aria-label={t("nav.ariaLabel")} onKeyDown={event => {
      if (event.key === "Escape" && settingsOpen) { setSettingsOpen(false); settingsButton.current?.focus(); }
    }}>
      <div className="brand-mark" aria-label={t("nav.homeLabel")}>
        <img
          className="brand-logo"
          src="/brand/lexiloop-logo.png"
          alt="LexiLoop"
        />
      </div>

      <LanguagePairSelector
        isOpen={pairSelectorOpen}
        languages={languages}
        selectedPair={selectedPair}
        draftSourceLanguageId={draftSourceLanguageId}
        draftTargetLanguageId={draftTargetLanguageId}
        message={pairSelectorMessage}
        isInvalid={isPairSelectorInvalid}
        onToggle={onTogglePairSelector}
        onSubmit={onSubmitPairSelector}
        onSourceChange={onDraftSourceChange}
        onTargetChange={onDraftTargetChange}
        onClose={onClosePairSelector}
      />

      <button type="button" className="nav-settings-toggle secondary-button" ref={settingsButton}
        id="nav-settings-toggle" aria-label={t("nav.settings")} aria-expanded={settingsOpen} aria-controls="nav-settings-actions"
        onClick={() => setSettingsOpen(value => !value)}>
        <svg viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><path d="M4 6h16M4 12h16M4 18h16M8 3v6M16 9v6M10 15v6" fill="none" stroke="currentColor" strokeWidth="1.7" /></svg>
      </button>
      <div id="nav-settings-actions" className={"nav-actions" + (settingsOpen ? " is-open" : "")}>
        <UiLanguageSwitcher />
        <ThemeControls />
        <button
          type="button"
          className="profile-button"
          aria-label={t("nav.profile")}
          title={profileActionLabel}
          onClick={() => { setSettingsOpen(false); onProfileClick(); }}
        >
          <span aria-hidden="true">P</span>
        </button>
        <button type="button" onClick={onSignOut}>{t("auth.signOut")}</button>
      </div>
    </nav>
  );
}
