import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { formatStamp } from "@/lib/format";
import type { ReviewEditionItem } from "@/lib/printLayouts/review";
import { LayoutDetails } from "../LayoutDetails";

export interface EditionSuggestionProps {
  item: ReviewEditionItem;
  busy: boolean;
  /** Stable. */
  onAccept: (item: ReviewEditionItem) => void;
  /** Stable. */
  onReject: (item: ReviewEditionItem) => void;
}

/** One proposed edition with all its fields. */
export const EditionSuggestion = memo(function EditionSuggestion({
  item,
  busy,
  onAccept,
  onReject,
}: EditionSuggestionProps) {
  const { t, i18n } = useTranslation();
  const layout = item.printLayout;
  return (
    <li className="flex min-w-0 flex-col gap-3 rounded-lg border border-border bg-surface p-3 text-sm">
      <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
        <h3 className="max-w-full break-words text-base font-semibold">
          <Link to={`/print-layouts/${layout.id}`} className="text-accent underline">
            {layout.name}
          </Link>
        </h3>
        <span className="text-fg-muted">
          {t("printReview.by", {
            author: item.authorDisplayName ?? t("printReview.unknownAuthor"),
          })}
        </span>
        <span className="text-fg-muted">{formatStamp(layout.updatedAt, i18n.language)}</span>
      </div>
      <LayoutDetails layout={layout} />
      <div className="flex flex-wrap gap-2">
        <Button variant="primary" size="sm" disabled={busy} onClick={() => onAccept(item)}>
          {t("printReview.accept")}
        </Button>
        <Button size="sm" disabled={busy} onClick={() => onReject(item)}>
          {t("printReview.reject")}
        </Button>
      </div>
    </li>
  );
});
