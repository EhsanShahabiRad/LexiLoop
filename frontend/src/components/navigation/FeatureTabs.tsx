import { useTranslation } from "react-i18next";
import type { FeatureTab } from "../../shared/appTypes";

type FeatureTabsProps = {
  activeTab: FeatureTab;
  onChange: (tab: FeatureTab) => void;
};

export function FeatureTabs({ activeTab, onChange }: FeatureTabsProps) {
  const { t } = useTranslation();

  return (
    <nav className="feature-tabs" aria-label={t("tabs.label")}>
      <button
        type="button"
        className={activeTab === "dictionary" ? "feature-tab active" : "feature-tab"}
        aria-current={activeTab === "dictionary" ? "page" : undefined}
        onClick={() => onChange("dictionary")}
      >
        <svg className="feature-tab-icon" viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><path d="M4 4h7v16H4zM13 4h7v16h-7z" fill="none" stroke="currentColor" strokeWidth="1.6" /></svg>
        {t("tabs.dictionary")}
      </button>
      <button
        type="button"
        className={activeTab === "saved" ? "feature-tab active" : "feature-tab"}
        aria-current={activeTab === "saved" ? "page" : undefined}
        onClick={() => onChange("saved")}
      >
        <svg className="feature-tab-icon" viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><path d="M6 3h12v18l-6-4-6 4z" fill="none" stroke="currentColor" strokeWidth="1.6" /></svg>
        {t("tabs.leitner")}
      </button>
      <button
        type="button"
        className={activeTab === "collections" ? "feature-tab active" : "feature-tab"}
        aria-current={activeTab === "collections" ? "page" : undefined}
        onClick={() => onChange("collections")}
      >
        <svg className="feature-tab-icon" viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><path d="M3 6h7l2 3h9v12H3z" fill="none" stroke="currentColor" strokeWidth="1.6" /></svg>
        {t("tabs.collections")}
      </button>
      <button type="button" className={activeTab === "review" ? "feature-tab active" : "feature-tab"}
        aria-current={activeTab === "review" ? "page" : undefined} onClick={() => onChange("review")}>
        <svg className="feature-tab-icon" viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><path d="M5 3h14v18H5zM8 11l3 3 5-6" fill="none" stroke="currentColor" strokeWidth="1.6" /></svg>
        {t("tabs.review")}
      </button>
      <button type="button" className="feature-tab disabled" disabled>
        {t("tabs.audio")} <span>{t("common.states.soon")}</span>
      </button>
      <button type="button" className={activeTab === "profile" ? "feature-tab active" : "feature-tab"}
        aria-current={activeTab === "profile" ? "page" : undefined} onClick={() => onChange("profile")}>
        <svg className="feature-tab-icon" viewBox="0 0 24 24" width="20" height="20" aria-hidden="true"><path d="M8 7a4 4 0 1 0 8 0 4 4 0 1 0-8 0M4 21v-2a8 8 0 0 1 16 0v2" fill="none" stroke="currentColor" strokeWidth="1.6" /></svg>
        {t("nav.profile")}
      </button>
    </nav>
  );
}
