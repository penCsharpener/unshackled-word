import { useTranslation } from "react-i18next";
import { Navigate, useSearchParams } from "react-router";
import { Tabs } from "@/components/Tabs";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { SpeakerAiTab } from "./speakerReview/SpeakerAiTab";
import { SpeakerOpenTab } from "./speakerReview/SpeakerOpenTab";
import { SpeakerProposalsTab } from "./speakerReview/SpeakerProposalsTab";

const TABS = ["ai", "proposals", "open"] as const;

/** "Sprecher prüfen" (`/edit/speakers`, Admin/Maintainer, roadmaps 0041.7f and 0041.8f). The tab, page and book are in the URL. */
export function SpeakerReviewPage() {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const [params, setParams] = useSearchParams();

  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  if (!hasWriteRole(user)) {
    return (
      <section className="mx-auto flex w-full max-w-4xl flex-col gap-4 p-4">
        <p role="alert" className="text-fg-muted">
          {t("admin.forbidden")}
        </p>
      </section>
    );
  }

  const active = TABS.find((tab) => tab === params.get("tab")) ?? TABS[0];
  return (
    <section className="mx-auto flex w-full max-w-4xl flex-col gap-4 p-4">
      <title>{t("speakerReview.title")}</title>
      <h1 className="text-2xl font-semibold">{t("speakerReview.title")}</h1>
      <Tabs
        label={t("speakerReview.title")}
        idPrefix="speaker-review"
        tabs={TABS.map((key) => ({ key, label: t(`speakerReview.tabs.${key}`) }))}
        active={active}
        onChange={(tab) => setParams({ tab }, { replace: true })}
      >
        {active === "ai" ? (
          <SpeakerAiTab />
        ) : active === "proposals" ? (
          <SpeakerProposalsTab />
        ) : (
          <SpeakerOpenTab />
        )}
      </Tabs>
    </section>
  );
}
