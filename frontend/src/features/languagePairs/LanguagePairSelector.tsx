import type { FormEvent } from "react";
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
          <span>Select a language pair</span>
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
            Source
            <select
              value={draftSourceLanguageId}
              onChange={(event) => onSourceChange(event.target.value)}
            >
              <option value="" disabled>
                Choose source
              </option>
              {languages.map((language) => (
                <option key={language.id} value={language.id}>
                  {language.name}
                </option>
              ))}
            </select>
          </label>
          <label>
            Target
            <select
              value={draftTargetLanguageId}
              onChange={(event) => onTargetChange(event.target.value)}
            >
              <option value="" disabled>
                Choose target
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
              Use Pair
            </button>
            <button type="button" className="secondary-button" onClick={onClose}>
              Cancel
            </button>
          </div>
        </form>
      )}
    </div>
  );
}
