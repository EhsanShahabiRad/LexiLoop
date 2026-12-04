import type { FormEvent } from "react";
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

  return (
    <nav className="app-nav" aria-label={t("nav.ariaLabel")}>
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

      <div className="nav-actions">
        <UiLanguageSwitcher />
        <ThemeControls />
        <button
          type="button"
          className="profile-button"
          aria-label={t("nav.profile")}
          title={profileActionLabel}
          onClick={onProfileClick}
        >
          <span aria-hidden="true">P</span>
        </button>
        <button type="button" onClick={onSignOut}>{t("auth.signOut")}</button>
      </div>
    </nav>
  );
}
