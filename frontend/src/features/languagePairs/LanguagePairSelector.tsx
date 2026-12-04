import { useId, type FormEvent } from "react";
import { useTranslation } from "react-i18next";
import type { LanguageDto, UserLanguagePairDto } from "../../api/types";

type LanguagePairSelectorProps = {
  isOpen: boolean;
  languages: LanguageDto[];
  selectedPair: UserLanguagePairDto | null;
  draftSourceLanguageId: string;
  draftTargetLanguageId: string;
  message: string;
  isInvalid: boolean;
  onToggle: () => void;
  onSubmit: (event: FormEvent<HTMLFormElement>) => void | Promise<void>;
  onSourceChange: (languageId: string) => void;
  onTargetChange: (languageId: string) => void;
  onClose: () => void;
};

export function LanguagePairSelector({
  isOpen,
  languages,
  selectedPair,
  draftSourceLanguageId,
  draftTargetLanguageId,
  message,
  isInvalid,
  onToggle,
  onSubmit,
  onSourceChange,
  onTargetChange,
  onClose,
}: LanguagePairSelectorProps) {
  const { t } = useTranslation();
  const panelId = useId();

  return (
    <div className="pair-selector">
      <button
        type="button"
        className="active-pair-pill"
        aria-expanded={isOpen}
        aria-controls={isOpen ? panelId : undefined}
        onClick={onToggle}
      >
        {selectedPair ? (
          <>
            <span className="pair-role">
              <span className="pair-role-label">{t("languagePair.learningShort")}:</span>
              <bdi>{selectedPair.sourceLanguage.name}</bdi>
            </span>
            <span aria-hidden="true">&middot;</span>
            <span className="pair-role">
              <span className="pair-role-label">{t("languagePair.referenceShort")}:</span>
              <bdi>{selectedPair.targetLanguage.name}</bdi>
            </span>
          </>
        ) : (
          <span>{t("languagePair.selectPair")}</span>
        )}
        <span aria-hidden="true" className="pair-caret">
          {isOpen ? "^" : "v"}
        </span>
      </button>

      {isOpen && (
        <form
          id={panelId}
          aria-label={t("languagePair.settings")}
          className="pair-selector-panel"
          onSubmit={(event) => void onSubmit(event)}
        >
          <label>
            {t("languagePair.learning")}
            <select
              value={draftSourceLanguageId}
              onChange={(event) => onSourceChange(event.target.value)}
            >
              <option value="" disabled>
                {t("languagePair.chooseLearning")}
              </option>
              {languages.map((language) => (
                <option key={language.id} value={language.id}>
                  {language.name}
                </option>
              ))}
            </select>
          </label>
          <label>
            {t("languagePair.reference")}
            <select
              value={draftTargetLanguageId}
              onChange={(event) => onTargetChange(event.target.value)}
            >
              <option value="" disabled>
                {t("languagePair.chooseReference")}
              </option>
              {languages.map((language) => (
                <option
                  disabled={language.id === draftSourceLanguageId}
                  key={language.id}
                  value={language.id}
                >
                  {language.name}
                </option>
              ))}
            </select>
          </label>
          {message && <small className="selector-validation">{message}</small>}
          <div className="pair-selector-actions">
            <button disabled={isInvalid} type="submit">
              {t("languagePair.apply")}
            </button>
            <button type="button" className="secondary-button" onClick={onClose}>
              {t("common.buttons.cancel")}
            </button>
          </div>
        </form>
      )}
    </div>
  );
}
