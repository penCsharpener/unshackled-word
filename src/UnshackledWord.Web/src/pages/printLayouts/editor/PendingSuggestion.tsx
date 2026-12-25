import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { StatusBadge } from "@/components/StatusBadge";
import { formatStamp } from "@/lib/format";
import type { PendingSuggestion as Pending, PrintProposal } from "@/lib/printLayouts/page";

export interface PendingSuggestionProps {
  pending: Pending;
  /** The editor already shows it. */
  loaded: boolean;
  busy: boolean;
  onLoad: () => void;
  onWithdraw: () => void;
}

/** The user's own suggestion that waits for this page: load it into the editor, or withdraw it. */
export function PendingSuggestion({
  pending,
  loaded,
  busy,
  onLoad,
  onWithdraw,
}: PendingSuggestionProps) {
  const { t, i18n } = useTranslation();
  const [confirm, setConfirm] = useState(false);
  return (
    <section
      aria-label={t("printPage.pendingTitle")}
      className="flex flex-col gap-2 rounded-md border border-border bg-surface p-3 text-sm"
    >
      <div className="flex flex-wrap items-center gap-2">
        <StatusBadge tone="info">{t("printPage.pendingTitle")}</StatusBadge>
        <span className="text-fg-muted">{formatStamp(pending.createdAt, i18n.language)}</span>
      </div>
      <p>{t("printPage.pending")}</p>
      {pending.stale && <p className="font-semibold">{t("printPage.pendingStale")}</p>}
      <div className="flex flex-wrap gap-2">
        <Button size="sm" disabled={busy || loaded} onClick={onLoad}>
          {t("printPage.loadPending")}
        </Button>
        <Button size="sm" disabled={busy} onClick={() => setConfirm(true)}>
          {t("printPage.withdraw")}
        </Button>
      </div>
      <Dialog
        open={confirm}
        onClose={() => setConfirm(false)}
        title={t("printPage.withdrawTitle")}
        footer={
          <>
            <Button
              variant="primary"
              onClick={() => {
                setConfirm(false);
                onWithdraw();
              }}
            >
              {t("printPage.withdraw")}
            </Button>
            <Button onClick={() => setConfirm(false)}>{t("printLayouts.cancel")}</Button>
          </>
        }
      >
        <p>{t("printPage.withdrawText")}</p>
      </Dialog>
    </section>
  );
}

/** The newest decision on the user's suggestions for this page, with the maintainer's reason. */
export function DecidedSuggestion({ proposal }: { proposal: PrintProposal }) {
  const { t, i18n } = useTranslation();
  return (
    <div className="flex flex-col gap-1 rounded-md border border-border bg-surface p-3 text-sm">
      <p className="font-semibold">
        {t(`printPage.decided.${proposal.state}`)}
        {proposal.decidedAt && (
          <span className="ml-2 font-normal text-fg-muted">
            {formatStamp(proposal.decidedAt, i18n.language)}
          </span>
        )}
      </p>
      {proposal.reason && <p>{t("printLayouts.stateNote.reason", { reason: proposal.reason })}</p>}
    </div>
  );
}
