import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { memo, useDeferredValue, useId, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { ProgressBar } from "@/components/ProgressBar";
import { StatTile } from "@/components/StatTile";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { StrongsGermanAgentFields } from "@/components/StrongsGermanAgentFields";
import { Switch } from "@/components/Switch";
import { TextField } from "@/components/TextField";
import { formatCost } from "@/lib/agent/format";
import {
  agentKeys,
  useAgentRun,
  useAgentRuns,
  useCancelAgentRun,
  useResumeAgentRun,
} from "@/lib/agent/queries";
import { type AgentRun, canResumeRun, isRunActive } from "@/lib/agent/types";
import { ApiError } from "@/lib/api";
import { useAgentChoice } from "@/lib/strongsGerman/agentChoice";
import {
  type StrongsGermanKind,
  type StrongsGermanRunRequest,
  strongsGermanApi,
} from "@/lib/strongsGerman/api";

const MODE = "strongs-german";
const DEFAULT_LIMIT = 100;
const MAX_LIMIT = 500;

/** The limit typed into the field: a whole number from 1 to 500, otherwise null. */
function parseLimit(text: string): number | null {
  const value = Number(text);
  return text.trim() !== "" && Number.isInteger(value) && value >= 1 && value <= MAX_LIMIT
    ? value
    : null;
}

function runTone(status: string): StatusTone {
  if (isRunActive(status)) return "info";
  if (status === "completed") return "ok";
  return status === "failed" ? "error" : "warning";
}

/** One row of the report: a proposal (its German text) or a rejected text (the validator's reason). */
interface ReportRowData {
  key: string;
  kind: StrongsGermanKind;
  outcome: "proposed" | "rejected";
  detail: string;
}

/** One report row; memoized, so typing in the filter re-renders only the table, not the rows that stay. */
const ReportRow = memo(function ReportRow({ row }: { row: ReportRowData }) {
  const { t } = useTranslation();
  return (
    <tr className="border-b border-border/50 align-top" data-testid="strongs-german-report-row">
      <td className="py-2 pr-4 pl-2">
        <Link to={`/bible/strongs/${row.key}`} className="text-accent underline">
          {row.key}
        </Link>
      </td>
      <td className="py-2 pr-4">{t(`strongsGerman.kinds.${row.kind}`)}</td>
      <td className="py-2 pr-4">
        <StatusBadge tone={row.outcome === "proposed" ? "info" : "error"}>
          {t(`strongsGerman.run.report.outcomes.${row.outcome}`)}
        </StatusBadge>
      </td>
      <td
        className={`py-2 whitespace-pre-line ${row.outcome === "rejected" ? "text-fg-muted" : ""}`}
        lang={row.outcome === "proposed" ? "de" : undefined}
      >
        {row.detail}
      </td>
    </tr>
  );
});

/**
 * Report of a German Strong's run: proposals with their text and rejected texts with the reason, as a collapsible section
 * (open at first) with a key filter and a scrolling table under a sticky header (as `CompositionRunReport`).
 */
export function StrongsGermanRunReport({ runId, status }: { runId: number; status: string }) {
  const { t, i18n } = useTranslation();
  const tableId = useId();
  const [filter, setFilter] = useState("");
  const deferred = useDeferredValue(filter);
  const report = useQuery({
    queryKey: ["maintainer", "strongs-german", "runs", runId, "report", status],
    queryFn: ({ signal }) => strongsGermanApi.runReport(runId, signal),
    staleTime: 0,
  });
  const data = report.data;
  const rows = useMemo<ReportRowData[]>(
    () =>
      data
        ? [
            ...data.proposals.map((p) => ({
              key: p.key,
              kind: p.kind,
              outcome: "proposed" as const,
              detail: p.text,
            })),
            ...data.items.map((item) => ({
              key: item.key,
              kind: item.kind,
              outcome: "rejected" as const,
              detail: item.reason,
            })),
          ]
        : [],
    [data],
  );
  const shown = useMemo(() => {
    const needle = deferred.trim().toUpperCase();
    return needle ? rows.filter((row) => row.key.toUpperCase().includes(needle)) : rows;
  }, [rows, deferred]);

  if (report.isError) return <FormError message={t("strongsGerman.run.report.failed")} />;
  if (!data) return null;
  if (rows.length === 0) {
    return (
      <span className="text-fg-muted">
        {isRunActive(status) ? null : t("strongsGerman.run.report.empty")}
      </span>
    );
  }
  const number = (value: number) => value.toLocaleString(i18n.language);

  return (
    <details open data-testid="strongs-german-run-report">
      <summary className="cursor-pointer font-medium">
        {t("strongsGerman.run.report.title", {
          proposed: number(data.proposed),
          rejected: number(data.rejected),
        })}
      </summary>
      <div className="mt-2 grid gap-2">
        <div className="flex flex-wrap items-end gap-3">
          <TextField
            size="sm"
            type="search"
            required={false}
            label={t("strongsGerman.run.report.filter")}
            placeholder={t("strongsGerman.run.report.filterPlaceholder")}
            value={filter}
            onChange={setFilter}
            aria-controls={tableId}
          />
          {deferred.trim() !== "" ? (
            <span className="text-sm text-fg-muted" role="status">
              {t("strongsGerman.run.report.shown", {
                shown: number(shown.length),
                total: number(rows.length),
              })}
            </span>
          ) : null}
        </div>
        <div id={tableId} className="max-h-96 overflow-auto rounded-md border border-border">
          <table className="w-full text-left text-sm">
            <thead className="sticky top-0 bg-surface">
              <tr className="border-b border-border">
                <th className="py-1 pr-4 pl-2 font-medium">
                  {t("strongsGerman.run.report.entry")}
                </th>
                <th className="py-1 pr-4 font-medium">{t("strongsGerman.run.report.kind")}</th>
                <th className="py-1 pr-4 font-medium">{t("strongsGerman.run.report.outcome")}</th>
                <th className="py-1 font-medium">{t("strongsGerman.run.report.detail")}</th>
              </tr>
            </thead>
            <tbody>
              {shown.map((row) => (
                <ReportRow key={`${row.key}-${row.kind}-${row.outcome}`} row={row} />
              ))}
            </tbody>
          </table>
          {shown.length === 0 ? (
            <p className="p-3 text-sm text-fg-muted">{t("strongsGerman.run.report.noMatch")}</p>
          ) : null}
        </div>
      </div>
    </details>
  );
}

/**
 * Progress of the German texts over all entries: "AI translated X of Y, Z outstanding" with a bar and a breakdown per kind (approved, awaiting review, rejected
 * by the check, outstanding). Loaded on mount and again whenever the shown run changes its status (`runStatus`), so a finished run shows its effect.
 */
export function StrongsGermanProgressPanel({ runStatus }: { runStatus?: string }) {
  const { t, i18n } = useTranslation();
  const progress = useQuery({
    queryKey: ["maintainer", "strongs-german", "progress", runStatus ?? null],
    queryFn: ({ signal }) => strongsGermanApi.progress(signal),
    staleTime: 0,
    placeholderData: keepPreviousData,
  });
  const data = progress.data;

  if (progress.isError) return <FormError message={t("strongsGerman.run.progress.failed")} />;
  if (!data) return null;
  const number = (value: number) => value.toLocaleString(i18n.language);
  const total = data.total;
  const done = total.approved + total.proposed;

  return (
    <div className="grid gap-2" data-testid="strongs-german-progress">
      <h3 className="font-medium">{t("strongsGerman.run.progress.title")}</h3>
      <p className="text-sm" role="status">
        {t("strongsGerman.run.progress.summary", {
          done: number(done),
          total: number(total.translatable),
          outstanding: number(total.outstanding),
        })}
      </p>
      <ProgressBar
        value={done}
        max={total.translatable}
        label={t("strongsGerman.run.progress.bar")}
        tone={total.outstanding === 0 ? "ok" : "info"}
      />
      <table className="w-full text-left text-sm">
        <thead className="text-fg-muted">
          <tr className="border-b border-border">
            <th className="py-1 pr-4 font-medium">{t("strongsGerman.run.report.kind")}</th>
            <th className="py-1 pr-4 font-medium">{t("strongsGerman.run.progress.approved")}</th>
            <th className="py-1 pr-4 font-medium">{t("strongsGerman.run.progress.proposed")}</th>
            <th className="py-1 pr-4 font-medium">{t("strongsGerman.run.progress.rejected")}</th>
            <th className="py-1 font-medium">{t("strongsGerman.run.progress.outstanding")}</th>
          </tr>
        </thead>
        <tbody className="tabular-nums">
          {data.kinds.map((kind) => (
            <tr key={kind.kind} className="border-b border-border/50">
              <td className="py-1 pr-4">
                {t(`strongsGerman.kinds.${kind.kind}`)}{" "}
                <span className="text-fg-muted">
                  (
                  {t("strongsGerman.run.progress.kindLine", {
                    done: number(kind.approved + kind.proposed),
                    total: number(kind.translatable),
                  })}
                  )
                </span>
              </td>
              <td className="py-1 pr-4">{number(kind.approved)}</td>
              <td className="py-1 pr-4">{number(kind.proposed)}</td>
              <td className="py-1 pr-4">{number(kind.rejected)}</td>
              <td className="py-1">{number(kind.outstanding)}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

/**
 * Wartung tab "Strong-Texte" (roadmap 0036.3): bulk AI translation of Strong's texts. Entry limit, "Abgelehnte erneut versuchen",
 * the shared profile/model fields, a dry-run estimate the start depends on, the newest run of mode `strongs-german` with
 * cancel/resume, and its report. Modelled on `VocabAgentRunCard`, whose rank range does not fit this run. The progress panel on top and the estimate
 * reload when the run changes its status, so the next estimate never shows the entries the finished run just did.
 */
export function StrongsGermanRunCard() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const number = (value: number) => value.toLocaleString(i18n.language);
  const choice = useAgentChoice();
  const [limitText, setLimitText] = useState(String(DEFAULT_LIMIT));
  const [includeRejected, setIncludeRejected] = useState(false);
  const [startedRunId, setStartedRunId] = useState<number>();

  const limit = parseLimit(limitText);
  const request: StrongsGermanRunRequest | null =
    limit !== null && choice.profile
      ? {
          limit,
          profile: choice.profile,
          ...(choice.model ? { model: choice.model } : {}),
          ...(includeRejected ? { includeRejected: true } : {}),
        }
      : null;

  const agentRuns = useAgentRuns();
  const latestRunId = agentRuns.data?.find((run) => run.mode === MODE)?.id;
  const runId = startedRunId ?? latestRunId ?? null;
  const run = useAgentRun(runId);
  const runData = run.data;
  const runActive = runData !== undefined && isRunActive(runData.status);

  const estimate = useQuery({
    queryKey: [
      "maintainer",
      "strongs-german",
      "runs",
      "estimate",
      request,
      runData?.status ?? null,
    ],
    queryFn: ({ signal }) =>
      strongsGermanApi.estimateRun(request as StrongsGermanRunRequest, signal),
    enabled: request !== null,
    retry: false,
    staleTime: 30_000,
    placeholderData: keepPreviousData,
  });

  const cancelRun = useCancelAgentRun();
  const resumeRun = useResumeAgentRun();

  const startRun = useMutation({
    mutationFn: (body: StrongsGermanRunRequest) => strongsGermanApi.startRun(body),
    onSuccess: (started: AgentRun) => {
      queryClient.setQueryData<AgentRun>(agentKeys.run(started.id), started);
      setStartedRunId(started.id);
      return queryClient.invalidateQueries({ queryKey: agentKeys.runs });
    },
  });

  const busy = runActive || startRun.isPending;
  const estimateData = estimate.isPlaceholderData ? undefined : estimate.data;
  const ready = request !== null && estimateData !== undefined && !busy;
  const noEntries = estimate.error instanceof ApiError && estimate.error.status === 404;

  return (
    <section className="grid gap-3" data-testid="strongs-german-run-card">
      <div className="grid gap-1">
        <h2 className="text-lg font-semibold">{t("strongsGerman.run.title")}</h2>
        <p className="text-sm text-fg-muted">{t("strongsGerman.run.intro")}</p>
      </div>
      <StrongsGermanProgressPanel runStatus={runData?.status} />
      <div className="flex flex-wrap items-end gap-3">
        <TextField
          type="number"
          size="sm"
          label={t("strongsGerman.run.limit")}
          title={t("strongsGerman.run.limitHint", { max: MAX_LIMIT })}
          min={1}
          max={MAX_LIMIT}
          value={limitText}
          onChange={setLimitText}
          invalid={limit === null}
          disabled={busy}
        />
        <Switch
          checked={includeRejected}
          onCheckedChange={setIncludeRejected}
          disabled={busy}
          title={t("strongsGerman.run.includeRejectedHint")}
        >
          {t("strongsGerman.run.includeRejected")}
        </Switch>
      </div>
      <StrongsGermanAgentFields disabled={busy} />
      <div>
        <Button
          variant="primary"
          size="sm"
          disabled={!ready}
          onClick={() => {
            if (request !== null && ready) startRun.mutate(request);
          }}
        >
          {startRun.isPending ? t("agent.dialog.starting") : t("strongsGerman.run.start")}
        </Button>
      </div>
      {limit === null ? (
        <span className="text-sm text-fg-muted">
          {t("strongsGerman.run.limitInvalid", { max: MAX_LIMIT })}
        </span>
      ) : request === null ? null : noEntries ? (
        <span className="text-sm text-fg-muted">{t("strongsGerman.run.noEntries")}</span>
      ) : estimate.isError ? (
        <FormError message={t("agent.dialog.estimate.failed")} />
      ) : estimateData ? (
        <div className="grid gap-3">
          <div className="grid grid-cols-2 gap-2 md:grid-cols-3">
            <StatTile title={t("strongsGerman.run.entries")} value={number(estimateData.entries)} />
            <StatTile title={t("strongsGerman.run.texts")} value={number(estimateData.texts)} />
            <StatTile
              title={t("agent.dialog.estimate.input")}
              value={number(estimateData.estimatedInputTokens)}
            />
            <StatTile
              title={t("agent.dialog.estimate.output")}
              value={number(estimateData.estimatedOutputTokens)}
            />
            <StatTile
              title={t("agent.dialog.estimate.cost")}
              value={formatCost(estimateData.estimatedCostUsd, i18n.language)}
            />
          </div>
          {estimateData.warnings.map((warning) => (
            <span key={warning} className="text-sm text-fg-muted">
              {warning}
            </span>
          ))}
        </div>
      ) : (
        <span role="status" className="text-sm text-fg-muted">
          {t("agent.dialog.estimate.loading")}
        </span>
      )}
      {startRun.error ? <FormError message={t("strongsGerman.run.startFailed")} /> : null}
      {cancelRun.isError ? <FormError message={t("agent.runs.cancelFailed")} /> : null}
      {resumeRun.isError ? <FormError message={t("agent.runs.resumeFailed")} /> : null}
      {runData ? (
        <div className="grid gap-2 rounded-md border border-border p-3 text-sm">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <StatusBadge tone={runTone(runData.status)}>
              {t(`agent.status.${runData.status}`)}
            </StatusBadge>
            <span className="tabular-nums text-fg-muted">
              {t("agent.runs.tokensCell", {
                input: number(runData.inputTokens),
                output: number(runData.outputTokens),
              })}{" "}
              · {formatCost(runData.costUsd, i18n.language)}
            </span>
          </div>
          {runData.statusNote ? <span className="text-fg-muted">{runData.statusNote}</span> : null}
          <div className="flex flex-wrap gap-2">
            {runActive ? (
              <Button
                variant="secondary"
                size="sm"
                disabled={cancelRun.isPending}
                onClick={() => cancelRun.mutate(runData.id)}
              >
                {t("agent.runs.cancel")}
              </Button>
            ) : null}
            {canResumeRun(runData.status) ? (
              <Button
                variant="secondary"
                size="sm"
                disabled={resumeRun.isPending}
                onClick={() => resumeRun.mutate({ id: runData.id })}
              >
                {t("agent.runs.resume")}
              </Button>
            ) : null}
          </div>
          <StrongsGermanRunReport runId={runData.id} status={runData.status} />
        </div>
      ) : null}
    </section>
  );
}
