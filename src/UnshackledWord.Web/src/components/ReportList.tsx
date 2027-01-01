import type { ReactNode } from "react";
import { useTranslation } from "react-i18next";
import { formatNumber } from "@/lib/chart";

/** A plain text (its own key) or any node with a key. */
export type ReportListItem = string | { key: string; content: ReactNode };

export interface ReportListProps {
  label: string;
  /** `total` may be larger than `items`: the list is capped. */
  list: { total: number; items: readonly ReportListItem[] };
  /** Text of the last line of a capped list; default "… and n more". */
  moreText?: (count: number) => ReactNode;
  /** On touch screens: the line that folds the list out is at least 44 px high. */
  touch?: boolean;
  /** Folded out from the start. */
  defaultOpen?: boolean;
}

/** A fold-out list with its count in the heading; renders nothing for a total of 0. */
export function ReportList({
  label,
  list,
  moreText,
  touch = false,
  defaultOpen = false,
}: ReportListProps) {
  const { t, i18n } = useTranslation();
  if (list.total === 0) return null;
  const more = list.total - list.items.length;
  return (
    <details
      open={defaultOpen}
      className="min-w-0 break-words rounded-md border border-border bg-surface px-3 py-2"
    >
      <summary
        className={`cursor-pointer text-sm font-medium ${touch ? "pointer-coarse:min-h-11 pointer-coarse:py-3" : ""}`}
      >
        {label} ({formatNumber(list.total, i18n.language)})
      </summary>
      <ul className="mt-2 flex flex-col gap-0.5 text-sm text-fg-muted">
        {list.items.map((item) =>
          typeof item === "string" ? (
            <li key={item}>{item}</li>
          ) : (
            <li key={item.key}>{item.content}</li>
          ),
        )}
        {more > 0 ? (
          <li>{moreText ? moreText(more) : t("reportList.more", { count: more })}</li>
        ) : null}
      </ul>
    </details>
  );
}
