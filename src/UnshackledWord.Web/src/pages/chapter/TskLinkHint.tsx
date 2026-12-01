import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { describeApiError } from "@/lib/api";

export interface TskLinkHintProps {
  /** pending selection of link mode (count and verse), if any */
  selection?: { verse: number; count: number };
  /** the last placement was sent as a suggestion (non-maintainers) */
  proposed: boolean;
  pending: boolean;
  error: unknown;
  onCancel: () => void;
}

/**
 * Hint bar of TSK link mode (roadmap 0024.5f) under the sticky chapter head: the pending selection, "linking…", the
 * error or the "suggestion sent" confirmation, with cancel / close. An overlay, so appearing never moves the verses.
 */
export function TskLinkHint({ selection, proposed, pending, error, onCancel }: TskLinkHintProps) {
  const { t } = useTranslation();
  return (
    <div
      role="status"
      data-testid="tsk-link-hint"
      className="absolute inset-x-0 top-full mt-1 flex flex-wrap items-center gap-2 rounded-md border border-mark-link bg-surface p-2 font-sans text-sm"
    >
      {selection && (
        <span>
          {t("bible.tskLink.selectionHint", { count: selection.count, verse: selection.verse })}
        </span>
      )}
      {proposed && !selection && !pending && (
        <span data-testid="tsk-link-proposed">{t("bible.tskCuration.proposal.sent")}</span>
      )}
      {pending && <span className="text-fg-muted">{t("bible.tskLink.linking")}</span>}
      {error != null && (
        <span role="alert">{describeApiError(error, t("bible.tskLink.linkError"))}</span>
      )}
      <Button variant="ghost" size="sm" onClick={onCancel}>
        {proposed && !selection ? t("bible.tskCuration.proposal.close") : t("bible.tskLink.cancel")}
      </Button>
    </div>
  );
}
