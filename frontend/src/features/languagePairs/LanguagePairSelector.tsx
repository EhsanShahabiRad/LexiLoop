import type { FormEvent } from "react";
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

  return (
    <div className="pair-selector">
      <button
        type="button"
        className="active-pair-pill"
        aria-expanded={isOpen}
        aria-haspopup="dialog"
        onClick={onToggle}
      >
        {selectedPair ? (
          <>
            <span>{selectedPair.sourceLanguage.name}</span>
            <span aria-hidden="true">&rarr;</span>
            <span>{selectedPair.targetLanguage.name}</span>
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
          className="pair-selector-panel"
          onSubmit={(event) => void onSubmit(event)}
        >
          <label>
            {t("languagePair.source")}
            <select
              value={draftSourceLanguageId}
              onChange={(event) => onSourceChange(event.target.value)}
            >
              <option value="" disabled>
                {t("languagePair.chooseSource")}
              </option>
              {languages.map((language) => (
                <option key={language.id} value={language.id}>
                  {language.name}
                </option>
              ))}
            </select>
          </label>
          <label>
            {t("languagePair.target")}
            <select
              value={draftTargetLanguageId}
              onChange={(event) => onTargetChange(event.target.value)}
            >
              <option value="" disabled>
                {t("languagePair.chooseTarget")}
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
              {t("languagePair.usePair")}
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
