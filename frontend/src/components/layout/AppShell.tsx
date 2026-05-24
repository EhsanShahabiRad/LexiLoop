import type { ReactNode } from "react";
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
  return (
    <main className="app-shell">
      <header className="app-intro">
        <div>
          <p className="eyebrow">Learning workspace</p>
          <h1>{tabHeading(activeTab)}</h1>
          <p>{tabDescription(activeTab)}</p>
        </div>
        <StatusMessage status={status} message={message} />
      </header>

      {children}
    </main>
  );
}

function tabHeading(tab: FeatureTab): string {
  if (tab === "saved") return "Your saved vocabulary";
  if (tab === "collections") return "Organize your word lists";
  return "Look up and save words";
}

function tabDescription(tab: FeatureTab): string {
  if (tab === "saved") {
    return "Review the meanings you have saved for the active language pair.";
  }

  if (tab === "collections") {
    return "Group saved meanings into reusable lists for future review and export.";
  }

  return "Search in the active language direction, then save useful meanings to your vocabulary.";
}
