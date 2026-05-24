import type { FormEvent } from "react";
import type { LanguageDto, UserLanguagePairDto } from "../../api/types";
import { LanguagePairSelector } from "../../features/languagePairs/LanguagePairSelector";

type TopNavbarProps = {
  languages: LanguageDto[];
  selectedPair: UserLanguagePairDto | null;
  pairSelectorOpen: boolean;
  draftSourceLanguageId: string;
  draftTargetLanguageId: string;
  pairSelectorMessage: string;
  isPairSelectorInvalid: boolean;
  profileActionLabel: string;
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
  onTogglePairSelector,
  onSubmitPairSelector,
  onDraftSourceChange,
  onDraftTargetChange,
  onClosePairSelector,
  onProfileClick,
}: TopNavbarProps) {
  return (
    <nav className="app-nav" aria-label="LexiLoop navigation">
      <div className="brand-mark" aria-label="LexiLoop home">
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

      <button
        type="button"
        className="profile-button"
        aria-label="Profile"
        title={profileActionLabel}
        onClick={onProfileClick}
      >
        <span aria-hidden="true">P</span>
      </button>
    </nav>
  );
}
