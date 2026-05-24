import { useTranslation } from "react-i18next";
import type { FeatureTab } from "../../shared/appTypes";

type FeatureTabsProps = {
  activeTab: FeatureTab;
  onChange: (tab: FeatureTab) => void;
};

export function FeatureTabs({ activeTab, onChange }: FeatureTabsProps) {
  const { t } = useTranslation();

  return (
    <div className="feature-tabs" role="tablist" aria-label={t("tabs.label")}>
      <button
        type="button"
        className={activeTab === "dictionary" ? "feature-tab active" : "feature-tab"}
        role="tab"
        aria-selected={activeTab === "dictionary"}
        onClick={() => onChange("dictionary")}
      >
        {t("tabs.dictionary")}
      </button>
      <button
        type="button"
        className={activeTab === "saved" ? "feature-tab active" : "feature-tab"}
        role="tab"
        aria-selected={activeTab === "saved"}
        onClick={() => onChange("saved")}
      >
        {t("tabs.saved")}
      </button>
      <button
        type="button"
        className={activeTab === "collections" ? "feature-tab active" : "feature-tab"}
        role="tab"
        aria-selected={activeTab === "collections"}
        onClick={() => onChange("collections")}
      >
        {t("tabs.collections")}
      </button>
      <button type="button" className="feature-tab disabled" disabled>
        {t("tabs.review")} <span>{t("common.states.soon")}</span>
      </button>
      <button type="button" className="feature-tab disabled" disabled>
        {t("tabs.audio")} <span>{t("common.states.soon")}</span>
      </button>
    </div>
  );
}
