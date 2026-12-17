import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import type { FeatureTab, LoadState } from "../../shared/appTypes";
import { StatusMessage } from "../ui/StatusMessage";

type AppShellProps = {
  activeTab: FeatureTab;
  status: LoadState;
  message: string;
  children: ReactNode;
};

export function AppShell({
  activeTab,
  status,
  message,
  children,
}: AppShellProps) {
  const { t } = useTranslation();

  return (
    <main className="app-shell">
      {activeTab !== "dictionary" && (
        <header className="app-intro">
          <div>
            <p className="eyebrow">{t("shell.eyebrow")}</p>
            <h1>{tabHeading(activeTab, t)}</h1>
            <p>{tabDescription(activeTab, t)}</p>
          </div>
          <StatusMessage status={status} message={message} />
        </header>
      )}

      {children}
    </main>
  );
}

function tabHeading(tab: FeatureTab, t: (key: string) => string): string {
  if (tab === "review") return t("review.title");
  if (tab === "profile") return t("nav.profile");
  if (tab === "saved") return t("listView.heading");
  if (tab === "collections") return t("shell.collectionsHeading");
  return t("shell.dictionaryHeading");
}

function tabDescription(tab: FeatureTab, t: (key: string) => string): string {
  if (tab === "review") return t("review.description");
  if (tab === "profile") return t("workspace.profileDescription");
  if (tab === "saved") {
    return t("listView.description");
  }

  if (tab === "collections") {
    return t("shell.collectionsDescription");
  }

  return t("shell.dictionaryDescription");
}
