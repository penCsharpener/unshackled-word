import { useQuery } from "@tanstack/react-query";
import { memo, useDeferredValue, useId, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { FormError } from "@/components/FormError";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { TextField } from "@/components/TextField";
import { isRunActive } from "@/lib/agent/types";
import {
  type CompositionRunItem,
  type CompositionRunItemKind,
  getCompositionRunReport,
} from "@/lib/composition/runApi";
import { wordMatcher } from "@/lib/composition/wordFilter";

const ITEM_TONE: Record<CompositionRunItemKind, StatusTone> = {
  rejected: "error",
  flagged: "warning",
};

/** One report row; memoized, so typing in the filter re-renders only the table, not the rows that stay. */
const ReportRow = memo(function ReportRow({ item }: { item: CompositionRunItem }) {
  const { t } = useTranslation();
  const hebrew = item.key.startsWith("H");
  return (
    <tr className="border-b border-border/50 align-top" data-testid="composition-report-row">
      <td className="py-2 pr-4 pl-2">
        <Link
          to={`/bible/strongs/${item.key}`}
          className="text-accent underline"
          aria-label={item.lemma ? `${item.lemma} ${item.key}` : item.key}
        >
          {item.lemma ? (
            <span
              lang={hebrew ? "he" : "grc"}
              dir={hebrew ? "rtl" : undefined}
              className="font-original text-base"
            >
              {item.lemma}
            </span>
          ) : null}
          {item.lemma ? " " : null}
          <span>{item.key}</span>
        </Link>
      </td>
      <td className="py-2 pr-4">
        <StatusBadge tone={ITEM_TONE[item.kind]}>
          {t(`maintainer.composition.run.report.kinds.${item.kind}`)}
        </StatusBadge>
      </td>
      <td className="py-2 pr-4">{item.answer ?? "–"}</td>
      <td className="py-2 text-fg-muted">{item.reason}</td>
    </tr>
  );
});

/**
 * Entries the composition run did not write (rejected and flagged), linked to the Strong's page: a collapsible
 * section (open at first) with a word filter (Greek/Hebrew without accents or points, Strong's key) and a table of
 * fixed height that scrolls by itself under a sticky header.
 */
export function CompositionRunReport({ runId, status }: { runId: number; status: string }) {
  const { t, i18n } = useTranslation();
  const tableId = useId();
  const [filter, setFilter] = useState("");
  const deferred = useDeferredValue(filter);
  const report = useQuery({
    queryKey: ["maintainer", "composition", "runs", runId, "report", status],
    queryFn: ({ signal }) => getCompositionRunReport(runId, signal),
    staleTime: 0,
  });
  const items = report.data?.items;
  const shown = useMemo(() => {
    const match = wordMatcher(deferred);
    return !items || !match ? (items ?? []) : items.filter((item) => match(item));
  }, [items, deferred]);

  if (report.isError) return <FormError message={t("maintainer.composition.run.report.failed")} />;
  const data = report.data;
  if (!data) return null;
  if (data.items.length === 0) {
    return (
      <span className="text-fg-muted">
        {isRunActive(status) ? null : t("maintainer.composition.run.report.empty")}
      </span>
    );
  }

  return (
    <details open data-testid="composition-run-report">
      <summary className="cursor-pointer font-medium">
        {t("maintainer.composition.run.report.title", {
          rejected: data.rejected.toLocaleString(i18n.language),
          flagged: data.flagged.toLocaleString(i18n.language),
        })}
      </summary>
      <div className="mt-2 grid gap-2">
        <div className="flex flex-wrap items-end gap-3">
          <TextField
            size="sm"
            type="search"
            required={false}
            label={t("maintainer.composition.run.report.filter")}
            placeholder={t("maintainer.composition.run.report.filterPlaceholder")}
            value={filter}
            onChange={setFilter}
            aria-controls={tableId}
          />
          {deferred.trim() !== "" ? (
            <span className="text-sm text-fg-muted" role="status">
              {t("maintainer.composition.run.report.shown", {
                shown: shown.length.toLocaleString(i18n.language),
                total: data.items.length.toLocaleString(i18n.language),
              })}
            </span>
          ) : null}
        </div>
        <div id={tableId} className="max-h-96 overflow-auto rounded-md border border-border">
          <table className="w-full text-left text-sm">
            <thead className="sticky top-0 bg-surface">
              <tr className="border-b border-border">
                <th className="py-1 pr-4 pl-2 font-medium">
                  {t("maintainer.composition.run.report.entry")}
                </th>
                <th className="py-1 pr-4 font-medium">
                  {t("maintainer.composition.run.report.kind")}
                </th>
                <th className="py-1 pr-4 font-medium">
                  {t("maintainer.composition.run.report.answer")}
                </th>
                <th className="py-1 font-medium">
                  {t("maintainer.composition.run.report.reason")}
                </th>
              </tr>
            </thead>
            <tbody>
              {shown.map((item) => (
                <ReportRow key={item.key} item={item} />
              ))}
            </tbody>
          </table>
          {shown.length === 0 ? (
            <p className="p-3 text-sm text-fg-muted">
              {t("maintainer.composition.run.report.noMatch")}
            </p>
          ) : null}
        </div>
      </div>
    </details>
  );
}
