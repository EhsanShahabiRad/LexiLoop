import type { FormEvent } from "react";
import type {
  DictionaryLookupResultDto,
  MeaningDto,
  UserLanguagePairDto,
} from "../../api/types";
import { EmptyState } from "../../components/ui/EmptyState";

type DictionaryTabProps = {
  selectedPair: UserLanguagePairDto | null;
  lookupText: string;
  lookupResult: DictionaryLookupResultDto | null;
  onLookupTextChange: (value: string) => void;
  onLookup: (event: FormEvent<HTMLFormElement>) => void | Promise<void>;
  onSaveMeaning: (meaning: MeaningDto) => void | Promise<void>;
};

export function DictionaryTab({
  selectedPair,
  lookupText,
  lookupResult,
  onLookupTextChange,
  onLookup,
  onSaveMeaning,
}: DictionaryTabProps) {
  return (
    <section className="tab-panel dictionary-view">
      <div className="panel lookup-panel primary-panel">
        <div className="panel-title">
          <h2>Dictionary Lookup</h2>
          <span>
            {selectedPair
              ? `${selectedPair.sourceLanguage.code} -> ${selectedPair.targetLanguage.code}`
              : "Choose a language pair"}
          </span>
        </div>
        <form
          className="inline-form lookup-form"
          onSubmit={(event) => void onLookup(event)}
        >
          <label>
            Text
            <input
              value={lookupText}
              onChange={(event) => onLookupTextChange(event.target.value)}
              placeholder="Search a word or phrase"
            />
          </label>
          <button type="submit" disabled={!selectedPair}>
            Lookup
          </button>
        </form>
        {lookupResult ? (
          <div className="result-block word-card">
            <div className="muted-line">
              {lookupResult.sourceLanguage} <span aria-hidden="true">&rarr;</span>{" "}
              {lookupResult.targetLanguage}
              {lookupResult.isCached ? " cached" : " new"}
            </div>
            <h3>{lookupResult.text}</h3>
            {lookupResult.meanings.length === 0 && <p>No meanings returned.</p>}
            {lookupResult.meanings.map((meaning) => (
              <div className="meaning-row" key={meaning.id}>
                <div>
                  <strong>{meaning.meaningText}</strong>
                  <small>{meaning.partOfSpeechName}</small>
                </div>
                <button type="button" onClick={() => void onSaveMeaning(meaning)}>
                  Save
                </button>
              </div>
            ))}
          </div>
        ) : (
          <EmptyState
            title="Start with a word."
            description="Your lookup results will appear here."
          />
        )}
      </div>
    </section>
  );
}
