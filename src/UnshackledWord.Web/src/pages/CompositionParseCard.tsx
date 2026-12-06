import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { StatTile } from "@/components/StatTile";
import { StatusBadge } from "@/components/StatusBadge";
import { ApiError } from "@/lib/api";
import { compositionCoverageKey } from "@/lib/composition/coverageApi";
import {
  type CompositionParseStatus,
  getCompositionParseStatus,
  startCompositionParse,
} from "@/lib/composition/parseApi";
import { formatStamp } from "@/lib/format";
import type { SeedReportList, SeedStepReport } from "@/lib/maintainer/seedJobs";

const POLL_MS = 1000;
const statusKey = ["maintainer", "composition", "parse"] as const;
const COUNTS = ["added", "changed", "removed", "unchanged", "protected"] as const;
const LISTS = [
  "added",
  "changed",
  "removed",
  "protected",
  "disagreements",
  "skippedExamples",
] as const;
const KEY_PREFIX = /^([GH]\d+[A-Za-z]*)(.*)$/s;

/** One list item of the report: a leading Strong's key links to its page, the rest is the job's text. */
function ReportItem({ item }: { item: string }) {
  const match = KEY_PREFIX.exec(item);
  if (!match) return <li>{item}</li>;
  return (
    <li>
      <Link className="underline" to={`/bible/strongs/${match[1]}`}>
        {match[1]}
      </Link>
      {match[2]}
    </li>
  );
}

function ReportListView({ name, list }: { name: string; list: SeedReportList }) {
  const { t, i18n } = useTranslation();
  if (list.total === 0) return null;
  return (
    <details className="rounded-md border border-border bg-surface px-3 py-2">
      <summary className="cursor-pointer text-sm font-medium">
        {t(`maintainer.composition.parse.lists.${name}`)} (
        {list.total.toLocaleString(i18n.language)})
      </summary>
      <ul className="mt-2 flex flex-col gap-0.5 text-sm text-fg-muted">
        {list.items.map((item) => (
          <ReportItem key={item} item={item} />
        ))}
        {list.total > list.items.length ? (
          <li>
            {t("maintainer.composition.parse.more", { count: list.total - list.items.length })}
          </li>
        ) : null}
      </ul>
    </details>
  );
}

/** Counts and lists of one parse report; a preview is the diff to the stored text-parse rows and writes nothing. */
function ParseDiff({ step }: { step: SeedStepReport }) {
  const { t, i18n } = useTranslation();
  const preview = step.action === "parsePreview";
  return (
    <div className="grid gap-3" aria-live="polite">
      <p className="text-sm">
        {preview
          ? t("maintainer.composition.parse.previewNote")
          : t("maintainer.composition.parse.doneNote")}
      </p>
      <ul className="flex flex-wrap gap-2">
        {COUNTS.filter((name) => step.counts[name] !== undefined).map((name) => (
          <li key={name}>
            <StatTile
              title={t(`maintainer.composition.parse.counts.${name}`)}
              value={(step.counts[name] ?? 0).toLocaleString(i18n.language)}
            />
          </li>
        ))}
      </ul>
      {LISTS.map((name) => {
        const list = step.lists[name];
        return list ? <ReportListView key={name} name={name} list={list} /> : null;
      })}
    </div>
  );
}

/** Job card of the tab "Wortbildung" (roadmap 0034.14f): re-reads the text sources; a preview shows the diff to the stored rows, "Übernehmen" writes it. */
export function CompositionParseCard() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();

  const status = useQuery({
    queryKey: statusKey,
    queryFn: ({ signal }) => getCompositionParseStatus(signal),
    refetchInterval: (query) => (query.state.data?.job?.status === "running" ? POLL_MS : false),
  });
  const start = useMutation({
    mutationFn: startCompositionParse,
    onSuccess: (job) => {
      queryClient.setQueryData<CompositionParseStatus>(statusKey, { job });
      return queryClient.invalidateQueries({ queryKey: statusKey });
    },
  });

  const job = status.data?.job;
  const running = job?.status === "running" || start.isPending;
  const step = job?.status === "succeeded" ? job.result?.steps[0] : undefined;
  const preview = step?.action === "parsePreview";
  const changes =
    (step?.counts.added ?? 0) + (step?.counts.changed ?? 0) + (step?.counts.removed ?? 0);

  // a written parse changes the coverage: the "ungeprüft" tile must drop without a reload
  const written = step?.action === "parse" ? job?.id : undefined;
  useEffect(() => {
    if (written) void queryClient.invalidateQueries({ queryKey: compositionCoverageKey });
  }, [written, queryClient]);

  const messages = [
    status.isError ? t("maintainer.composition.parse.loadFailed") : null,
    start.error instanceof ApiError && start.error.status === 409
      ? t("maintainer.composition.parse.conflict")
      : start.error
        ? t("maintainer.composition.parse.startFailed")
        : null,
    job?.status === "failed"
      ? `${t("maintainer.composition.parse.failed")} ${job.error ?? ""}`
      : null,
  ].filter((message): message is string => message !== null);

  return (
    <li className="grid gap-3 py-3">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="grid max-w-prose gap-1">
          <span className="font-medium">{t("maintainer.composition.parse.title")}</span>
          <span className="text-sm text-fg-muted">{t("maintainer.composition.parse.intro")}</span>
          <span className="text-sm text-fg-muted tabular-nums">
            {step && job?.finishedAt
              ? t(
                  preview
                    ? "maintainer.composition.parse.lastPreview"
                    : "maintainer.composition.parse.last",
                  {
                    time: formatStamp(job.finishedAt, i18n.language),
                    added: (step.counts.added ?? 0).toLocaleString(i18n.language),
                    changed: (step.counts.changed ?? 0).toLocaleString(i18n.language),
                    removed: (step.counts.removed ?? 0).toLocaleString(i18n.language),
                  },
                )
              : t("maintainer.composition.parse.never")}
          </span>
        </div>
        <div className="flex items-center gap-2">
          {running ? (
            <StatusBadge tone="info">{t("maintainer.composition.parse.running")}</StatusBadge>
          ) : null}
          <Button
            variant="secondary"
            size="sm"
            disabled={running}
            onClick={() => start.mutate(true)}
          >
            {t("maintainer.composition.parse.preview")}
          </Button>
          <Button
            variant="secondary"
            size="sm"
            disabled={running || !preview || changes === 0}
            onClick={() => start.mutate(false)}
          >
            {t("maintainer.composition.parse.apply")}
          </Button>
        </div>
      </div>
      <FormError message={messages.join(" ")} />
      {step ? <ParseDiff step={step} /> : null}
    </li>
  );
}
