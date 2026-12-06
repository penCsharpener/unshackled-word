import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { memo, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { StatTile } from "@/components/StatTile";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { ApiError } from "@/lib/api";
import {
  type CompositionWriteBackStatus,
  getCompositionWriteBackStatus,
  parseWriteBackRows,
  startCompositionWriteBack,
  type WriteBackAction,
  type WriteBackRow,
} from "@/lib/composition/writeBackApi";
import { formatStamp } from "@/lib/format";

const POLL_MS = 1000;
const statusKey = ["maintainer", "composition", "to-vocab"] as const;
const COUNTS = ["candidates", "inserted", "replaced", "unchanged", "conflicts", "skipped"] as const;
const TONES: Record<WriteBackAction, StatusTone> = {
  insert: "ok",
  replace: "info",
  conflict: "warning",
  skip: "neutral",
};
// the two reasons of a conflict get a translation; every other reason is shown as the job wrote it (English, like the other seed reports)
const CONFLICT_REASONS: Record<string, string> = {
  "the vocab root is manual": "manual",
  "the vocab root differs and the set is not human": "notHuman",
};

const WriteBackRowView = memo(function WriteBackRowView({ row }: { row: WriteBackRow }) {
  const { t } = useTranslation();
  const reasonKey = row.reason ? CONFLICT_REASONS[row.reason] : undefined;
  return (
    <tr className="border-t border-border align-top">
      <td className="py-1.5 pr-3">
        <Link className="underline" to={`/bible/strongs/${row.key}`}>
          {row.key}
        </Link>
      </td>
      <td className="py-1.5 pr-3">
        <Link className="underline" to={`/edit/vocab/${row.entryId}`}>
          {row.word}
        </Link>
      </td>
      <td className="py-1.5 pr-3 text-fg-muted">
        {row.before ?? "–"} → {row.after ?? "–"}
      </td>
      <td className="py-1.5 pr-3">
        <StatusBadge tone={TONES[row.action]}>
          {t(`maintainer.composition.writeBack.actions.${row.action}`)}
        </StatusBadge>
      </td>
      <td className="py-1.5 text-fg-muted">
        {reasonKey ? t(`maintainer.composition.writeBack.reasons.${reasonKey}`) : row.reason}
      </td>
    </tr>
  );
});

function WriteBackTable({ rows, label }: { rows: WriteBackRow[]; label: string }) {
  const { t } = useTranslation();
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-left text-sm" aria-label={label}>
        <thead>
          <tr className="text-fg-muted">
            <th className="pb-1 pr-3 font-medium">{t("maintainer.composition.writeBack.key")}</th>
            <th className="pb-1 pr-3 font-medium">{t("maintainer.composition.writeBack.word")}</th>
            <th className="pb-1 pr-3 font-medium">
              {t("maintainer.composition.writeBack.change")}
            </th>
            <th className="pb-1 pr-3 font-medium">
              {t("maintainer.composition.writeBack.action")}
            </th>
            <th className="pb-1 font-medium">{t("maintainer.composition.writeBack.reason")}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <WriteBackRowView key={`${row.key}:${row.action}`} row={row} />
          ))}
        </tbody>
      </table>
    </div>
  );
}

/** Job card of the tab "Wortbildung" (roadmap 0034.11f): confirmed composition sets to the vocab roots, with a preview list, the apply button and the result list. */
export function CompositionVocabWriteBackCard() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const number = (value: number) => value.toLocaleString(i18n.language);

  const status = useQuery({
    queryKey: statusKey,
    queryFn: ({ signal }) => getCompositionWriteBackStatus(signal),
    refetchInterval: (query) => (query.state.data?.job?.status === "running" ? POLL_MS : false),
  });
  const start = useMutation({
    mutationFn: startCompositionWriteBack,
    onSuccess: (job) => {
      queryClient.setQueryData<CompositionWriteBackStatus>(statusKey, { job });
      return queryClient.invalidateQueries({ queryKey: statusKey });
    },
  });

  const job = status.data?.job;
  const running = job?.status === "running" || start.isPending;
  const step = job?.status === "succeeded" ? job.result?.steps[0] : undefined;
  const preview = step?.action === "vocabWriteBackPreview";
  const writes = (step?.counts.inserted ?? 0) + (step?.counts.replaced ?? 0);

  // the lists are capped by the job (200 each); the totals say how many more there are
  const lists = useMemo(
    () => ({
      replaced: parseWriteBackRows(step?.lists.replaced?.items),
      inserted: parseWriteBackRows(step?.lists.inserted?.items),
      conflicts: parseWriteBackRows(step?.lists.conflicts?.items),
      skipped: parseWriteBackRows(step?.lists.skippedRows?.items),
    }),
    [step],
  );
  const totals: Record<keyof typeof lists, number> = {
    replaced: step?.lists.replaced?.total ?? 0,
    inserted: step?.lists.inserted?.total ?? 0,
    conflicts: step?.lists.conflicts?.total ?? 0,
    skipped: step?.lists.skippedRows?.total ?? 0,
  };

  const messages = [
    status.isError ? t("maintainer.composition.writeBack.loadFailed") : null,
    start.error instanceof ApiError && start.error.status === 409
      ? t("maintainer.composition.writeBack.conflict")
      : start.error
        ? t("maintainer.composition.writeBack.startFailed")
        : null,
    job?.status === "failed"
      ? `${t("maintainer.composition.writeBack.failed")} ${job.error ?? ""}`
      : null,
  ].filter((message): message is string => message !== null);

  return (
    <li className="grid gap-3 py-3">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="grid max-w-prose gap-1">
          <span className="font-medium">{t("maintainer.composition.writeBack.title")}</span>
          <span className="text-sm text-fg-muted">
            {t("maintainer.composition.writeBack.intro")}
          </span>
          <span className="text-sm text-fg-muted tabular-nums">
            {step && job?.finishedAt
              ? t(
                  preview
                    ? "maintainer.composition.writeBack.lastPreview"
                    : "maintainer.composition.writeBack.last",
                  {
                    time: formatStamp(job.finishedAt, i18n.language),
                    written: number(writes),
                    conflicts: number(step.counts.conflicts ?? 0),
                    skipped: number(step.counts.skipped ?? 0),
                  },
                )
              : t("maintainer.composition.writeBack.never")}
          </span>
        </div>
        <div className="flex items-center gap-2">
          {running ? (
            <StatusBadge tone="info">{t("maintainer.composition.writeBack.running")}</StatusBadge>
          ) : null}
          <Button
            variant="secondary"
            size="sm"
            disabled={running}
            onClick={() => start.mutate(true)}
          >
            {t("maintainer.composition.writeBack.preview")}
          </Button>
          <Button
            variant="secondary"
            size="sm"
            disabled={running || !preview || writes === 0}
            onClick={() => start.mutate(false)}
          >
            {t("maintainer.composition.writeBack.apply")}
          </Button>
        </div>
      </div>
      <FormError message={messages.join(" ")} />
      {step ? (
        <div className="grid gap-3">
          <ul className="flex flex-wrap gap-2">
            {COUNTS.filter((name) => step.counts[name] !== undefined).map((name) => (
              <li key={name}>
                <StatTile
                  title={t(`maintainer.composition.writeBack.counts.${name}`)}
                  value={number(step.counts[name] ?? 0)}
                />
              </li>
            ))}
          </ul>
          {(["replaced", "inserted", "conflicts", "skipped"] as const).map((name) =>
            totals[name] > 0 ? (
              <details
                key={name}
                open={name !== "skipped"}
                className="rounded-md border border-border bg-surface px-3 py-2"
              >
                <summary className="cursor-pointer text-sm font-medium">
                  {t(`maintainer.composition.writeBack.lists.${name}`)} ({number(totals[name])})
                </summary>
                <div className="mt-2 grid gap-2">
                  <WriteBackTable
                    rows={lists[name]}
                    label={t(`maintainer.composition.writeBack.lists.${name}`)}
                  />
                  {totals[name] > lists[name].length ? (
                    <p className="text-sm text-fg-muted">
                      {t("maintainer.seedJobs.more", { count: totals[name] - lists[name].length })}
                    </p>
                  ) : null}
                </div>
              </details>
            ) : null,
          )}
        </div>
      ) : null}
    </li>
  );
}
