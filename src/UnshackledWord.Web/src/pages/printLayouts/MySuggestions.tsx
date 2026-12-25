import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { formatStamp } from "@/lib/format";
import type { PrintProposal } from "@/lib/printLayouts/page";
import { useMyPrintProposals } from "@/lib/printLayouts/review";
import { printPagePath } from "./PrintPageEditor";

const TONES: Partial<Record<PrintProposal["state"], StatusTone>> = {
  pending: "info",
  accepted: "ok",
  rejected: "error",
};

/** The signed-in user's page suggestions, newest first; replaced and withdrawn ones are left out. */
export function MySuggestions() {
  const { t } = useTranslation();
  const mine = useMyPrintProposals(true);
  const shown = mine.data?.filter((p) => p.state !== "superseded");
  if (!shown?.length) return null;
  return (
    <section aria-label={t("printReview.mine")} className="flex flex-col gap-2">
      <h2 className="text-lg font-semibold">{t("printReview.mine")}</h2>
      <ul className="grid gap-2">
        {shown.map((proposal) => (
          <Suggestion key={proposal.id} proposal={proposal} />
        ))}
      </ul>
    </section>
  );
}

const Suggestion = memo(function Suggestion({ proposal }: { proposal: PrintProposal }) {
  const { t, i18n } = useTranslation();
  return (
    <li className="flex flex-col gap-1 rounded-md border border-border bg-surface p-3 text-sm">
      <div className="flex flex-wrap items-center gap-2">
        <Link
          to={printPagePath(proposal.printLayoutId, proposal.page)}
          className="max-w-full break-words font-medium text-accent hover:underline"
        >
          {t("printReview.mineLink", { name: proposal.printLayoutName, page: proposal.page })}
        </Link>
        <StatusBadge tone={TONES[proposal.state] ?? "neutral"}>
          {t(`printReview.state.${proposal.state}`)}
        </StatusBadge>
        <span className="text-fg-muted">{formatStamp(proposal.createdAt, i18n.language)}</span>
      </div>
      {proposal.reason && <p>{t("printLayouts.stateNote.reason", { reason: proposal.reason })}</p>}
    </li>
  );
});
