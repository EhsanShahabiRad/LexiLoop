import type { FeatureTab } from "../../shared/appTypes";

type FeatureTabsProps = {
  activeTab: FeatureTab;
  onChange: (tab: FeatureTab) => void;
};

export function FeatureTabs({ activeTab, onChange }: FeatureTabsProps) {
  return (
    <div className="feature-tabs" role="tablist" aria-label="LexiLoop features">
      <button
        type="button"
        className={activeTab === "dictionary" ? "feature-tab active" : "feature-tab"}
        role="tab"
        aria-selected={activeTab === "dictionary"}
        onClick={() => onChange("dictionary")}
      >
        Dictionary
      </button>
      <button
        type="button"
        className={activeTab === "saved" ? "feature-tab active" : "feature-tab"}
        role="tab"
        aria-selected={activeTab === "saved"}
        onClick={() => onChange("saved")}
      >
        Saved
      </button>
      <button
        type="button"
        className={activeTab === "collections" ? "feature-tab active" : "feature-tab"}
        role="tab"
        aria-selected={activeTab === "collections"}
        onClick={() => onChange("collections")}
      >
        Collections
      </button>
      <button type="button" className="feature-tab disabled" disabled>
        Review <span>soon</span>
      </button>
      <button type="button" className="feature-tab disabled" disabled>
        Audio <span>soon</span>
      </button>
    </div>
  );
}
