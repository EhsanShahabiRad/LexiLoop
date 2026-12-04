import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { api, type ApiClient } from "./api/client";
import type { SessionUser } from "./api/types";
import { AppShell } from "./components/layout/AppShell";
import { FeatureTabs } from "./components/navigation/FeatureTabs";
import { TopNavbar } from "./components/navigation/TopNavbar";
import { useLanguagePairs } from "./features/languagePairs/hooks/useLanguagePairs";
import { PairWorkspace } from "./features/PairWorkspace";
import { ProfileTab } from "./features/profile/ProfileTab";
import type { FeatureTab } from "./shared/appTypes";
import { useAsyncStatus } from "./shared/useAsyncStatus";
import { EmptyState } from "./components/ui/EmptyState";
import { StatusMessage } from "./components/ui/StatusMessage";

function App({ user, onSignOut, client = api }: {
  user: SessionUser; onSignOut: () => void; client?: ApiClient;
}) {
  const { t } = useTranslation();
  const [activeTab, setActiveTab] = useState<FeatureTab>("dictionary");
  const status = useAsyncStatus();
  const pairs = useLanguagePairs({ run: status.run, setMessage: status.setMessage, client });
  useEffect(() => { void pairs.bootstrap(); }, [pairs.bootstrap]);
  return <div className="app-frame">
    <TopNavbar languages={pairs.languages} selectedPair={pairs.selectedPair}
      pairSelectorOpen={pairs.pairSelectorOpen} draftSourceLanguageId={pairs.draftSourceLanguageId}
      draftTargetLanguageId={pairs.draftTargetLanguageId} pairSelectorMessage={pairs.visiblePairSelectorMessage}
      isPairSelectorInvalid={pairs.isPairSelectorInvalid || status.status === "loading"}
      profileActionLabel={t("auth.signedInAs", { name: user.displayName || user.email })}
      onSignOut={onSignOut} onTogglePairSelector={() => pairs.setPairSelectorOpen(current => !current)}
      onSubmitPairSelector={pairs.confirmNavbarLanguagePair} onDraftSourceChange={pairs.changeDraftSourceLanguage}
      onDraftTargetChange={pairs.changeDraftTargetLanguage} onClosePairSelector={() => pairs.setPairSelectorOpen(false)}
      onProfileClick={() => setActiveTab("profile")} />
    <FeatureTabs activeTab={activeTab} onChange={setActiveTab} />
    <AppShell activeTab={activeTab} status={status.status} message={status.message}>
      {(status.status === "error" || !pairs.selectedPair) && <StatusMessage status={status.status}
        message={status.status === "loading" ? t("workspace.loading") : status.message} compact />}
      {status.status === "error" && <button onClick={() => void pairs.bootstrap()}>{t("auth.retry")}</button>}
      {activeTab === "profile" && <ProfileTab user={user} pair={pairs.selectedPair} onSignOut={onSignOut}
        onChoosePair={() => { pairs.setPairSelectorOpen(true); window.scrollTo?.({ top: 0 }); }} />}
      {pairs.selectedPair ? <PairWorkspace key={user.id + ":" + pairs.selectedPair.id}
        pair={pairs.selectedPair} userId={user.id} activeTab={activeTab} client={client} />
        : activeTab !== "profile" && status.status !== "loading" && <EmptyState
          title={t("dictionary.search.choosePair")} description={t("workspace.choosePairHint")} />}
    </AppShell>
  </div>;
}

export default App;
