import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { memo, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { Select } from "@/components/Select";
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
import {
  type FormFillLanguage,
  type FormFillRunRequest,
  formFillAgentChoice,
  formFillApi,
  useFormFillAgentChoice,
} from "@/lib/formFill/api";

const MODE = "form-fill";
const DEFAULT_LIMIT = 20;
const MAX_LIMIT = 500;
const LANGUAGES: FormFillLanguage[] = ["grc", "hbo", "arc"];
const TABLE_FILTER_MAX = 80;
const TABLE_FILTER_PATTERN = /^[A-Za-z]+(\.[A-Za-z]+)*(\.\*)?$/;

/** The table filter typed into the field is empty (every table), a table id or a prefix ending in `.*`. */
function isTableFilter(text: string): boolean {
  const value = text.trim();
  return value === "" || (value.length <= TABLE_FILTER_MAX && TABLE_FILTER_PATTERN.test(value));
}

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

interface RejectedRowData {
  key: string;
  lemmaKey: string;
  code: string;
  kind: string;
  detail: string;
}

const RejectedRow = memo(function RejectedRow({ row }: { row: RejectedRowData }) {
  return (
    <tr className="border-b border-border/50 align-top" data-testid="form-fill-report-row">
      <td className="py-2 pr-4 pl-2">{row.lemmaKey}</td>
      <td className="py-2 pr-4 font-mono">{row.code}</td>
      <td className="py-2 pr-4">{row.kind}</td>
      <td className="py-2 text-fg-muted">{row.detail}</td>
    </tr>
  );
});

/** Report of a form-fill run: how many forms wait for review, the `null` answers and the answers the validator rejected. */
export function FormFillRunReport({ runId, status }: { runId: number; status: string }) {
  const { t, i18n } = useTranslation();
  const report = useQuery({
    queryKey: ["maintainer", "form-fill", "runs", runId, "report", status],
    queryFn: ({ signal }) => formFillApi.runReport(runId, signal),
    staleTime: 0,
  });
  const data = report.data;
  const rows = useMemo<RejectedRowData[]>(
    () =>
      data
        ? data.items.map((item) => ({
            key: `${item.lemmaKey}|${item.code}|${item.kind}`,
            lemmaKey: item.lemmaKey,
            code: item.code,
            kind: t(`formFill.run.report.kinds.${item.kind}`, { defaultValue: item.kind }),
            detail: item.reason ?? item.form ?? "",
          }))
        : [],
    [data, t],
  );

  if (report.isError) return <FormError message={t("formFill.run.report.failed")} />;
  if (!data) return null;
  if (data.proposed === 0 && rows.length === 0) {
    return (
      <span className="text-fg-muted">
        {isRunActive(status) ? null : t("formFill.run.report.empty")}
      </span>
    );
  }
  const number = (value: number) => value.toLocaleString(i18n.language);

  return (
    <details open data-testid="form-fill-run-report">
      <summary className="cursor-pointer font-medium">
        {t("formFill.run.report.title", {
          proposed: number(data.proposed),
          nulls: number(data.nulls),
          rejected: number(data.rejected),
        })}
      </summary>
      {data.proposed > 0 ? (
        <p className="mt-1 text-fg-muted" data-testid="form-fill-run-reviewed">
          {t("formFill.run.report.reviewed", {
            confirmed: number(data.reviewConfirmed),
            edited: number(data.reviewEdited),
            rejected: number(data.reviewRejected),
            open: number(
              Math.max(
                0,
                data.proposed - data.reviewConfirmed - data.reviewEdited - data.reviewRejected,
              ),
            ),
          })}
        </p>
      ) : null}
      {rows.length > 0 ? (
        <div className="mt-2 max-h-80 overflow-auto rounded-md border border-border">
          <table className="w-full text-left text-sm">
            <thead className="sticky top-0 bg-surface">
              <tr className="border-b border-border">
                <th className="py-1 pr-4 pl-2 font-medium">{t("formFill.review.filterLemma")}</th>
                <th className="py-1 pr-4 font-medium">{t("formFill.run.report.code")}</th>
                <th className="py-1 pr-4 font-medium">{t("formFill.run.report.kind")}</th>
                <th className="py-1 font-medium">{t("formFill.run.report.reason")}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => (
                <RejectedRow key={row.key} row={row} />
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </details>
  );
}

/**
 * Run card "Formen ergänzen (KI)" on Wartung → KI (roadmap 0037.11f): bulk AI run of mode `form-fill` over the most frequent lemma groups
 * with empty paradigm cells. Language, part of speech, table filter, group limit, "Abgelehnte erneut versuchen", profile and model (own remembered choice),
 * a dry-run estimate the start depends on, the newest run with cancel/resume, and its report. Modelled on `StrongsGermanRunCard`.
 */
export function FormFillRunCard() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const number = (value: number) => value.toLocaleString(i18n.language);
  const choice = useFormFillAgentChoice();
  const [language, setLanguage] = useState<FormFillLanguage>("grc");
  const [partOfSpeech, setPartOfSpeech] = useState("verb");
  const [tableFilter, setTableFilter] = useState("");
  const [limitText, setLimitText] = useState(String(DEFAULT_LIMIT));
  const [includeRejected, setIncludeRejected] = useState(false);
  const [startedRunId, setStartedRunId] = useState<number>();

  const limit = parseLimit(limitText);
  const tableFilterValid = isTableFilter(tableFilter);
  const request: FormFillRunRequest | null =
    limit !== null && tableFilterValid && choice.profile
      ? {
          language,
          limit,
          profile: choice.profile,
          ...(partOfSpeech ? { partOfSpeech } : {}),
          ...(tableFilter.trim() ? { tableFilter: tableFilter.trim() } : {}),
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
    queryKey: ["maintainer", "form-fill", "runs", "estimate", request, runData?.status ?? null],
    queryFn: ({ signal }) => formFillApi.estimateRun(request as FormFillRunRequest, signal),
    enabled: request !== null,
    retry: false,
    staleTime: 30_000,
    placeholderData: keepPreviousData,
  });

  const cancelRun = useCancelAgentRun();
  const resumeRun = useResumeAgentRun();
  const startRun = useMutation({
    mutationFn: (body: FormFillRunRequest) => formFillApi.startRun(body),
    onSuccess: (started: AgentRun) => {
      queryClient.setQueryData<AgentRun>(agentKeys.run(started.id), started);
      setStartedRunId(started.id);
      return queryClient.invalidateQueries({ queryKey: agentKeys.runs });
    },
  });

  const busy = runActive || startRun.isPending;
  const estimateData = estimate.isPlaceholderData ? undefined : estimate.data;
  const ready = request !== null && estimateData !== undefined && !busy;
  const noGroups = estimate.error instanceof ApiError && estimate.error.status === 404;

  return (
    <section className="grid gap-3" data-testid="form-fill-run-card">
      <div className="grid gap-1">
        <h2 className="text-lg font-semibold">{t("formFill.run.title")}</h2>
        <p className="text-sm text-fg-muted">{t("formFill.run.intro")}</p>
      </div>
      <div className="flex flex-wrap items-end gap-3">
        <Select
          label={t("formFill.run.language")}
          value={language}
          onChange={(value) => setLanguage(value as FormFillLanguage)}
          disabled={busy}
          options={LANGUAGES.map((value) => ({
            value,
            label: t(`formFill.run.languages.${value}`),
          }))}
        />
        <Select
          label={t("formFill.run.partOfSpeech")}
          value={partOfSpeech}
          onChange={setPartOfSpeech}
          disabled={busy}
          options={[
            { value: "", label: t("formFill.run.allParts") },
            { value: "verb", label: t("bible.grammar.partOfSpeech.verb") },
          ]}
        />
        <TextField
          size="sm"
          required={false}
          label={t("formFill.run.tableFilter")}
          title={t("formFill.run.tableFilterHint")}
          placeholder={t("formFill.run.tableFilterPlaceholder")}
          value={tableFilter}
          onChange={setTableFilter}
          invalid={!tableFilterValid}
          disabled={busy}
        />
        <TextField
          type="number"
          size="sm"
          label={t("formFill.run.limit")}
          title={t("formFill.run.limitHint", { max: MAX_LIMIT })}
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
          title={t("formFill.run.includeRejectedHint")}
        >
          {t("formFill.run.includeRejected")}
        </Switch>
      </div>
      <StrongsGermanAgentFields disabled={busy} store={formFillAgentChoice} />
      <div>
        <Button
          variant="primary"
          size="sm"
          disabled={!ready}
          onClick={() => {
            if (request !== null && ready) startRun.mutate(request);
          }}
        >
          {startRun.isPending ? t("agent.dialog.starting") : t("formFill.run.start")}
        </Button>
      </div>
      {!tableFilterValid ? (
        <span className="text-sm text-fg-muted">{t("formFill.run.tableFilterInvalid")}</span>
      ) : limit === null ? (
        <span className="text-sm text-fg-muted">
          {t("formFill.run.limitInvalid", { max: MAX_LIMIT })}
        </span>
      ) : request === null ? null : noGroups ? (
        <span className="text-sm text-fg-muted">{t("formFill.run.noGroups")}</span>
      ) : estimate.isError ? (
        <FormError message={t("agent.dialog.estimate.failed")} />
      ) : estimateData ? (
        <div className="grid gap-3">
          <div className="grid grid-cols-2 gap-2 md:grid-cols-3">
            <StatTile title={t("formFill.run.groups")} value={number(estimateData.groups)} />
            <StatTile title={t("formFill.run.slots")} value={number(estimateData.slots)} />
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
      {startRun.error ? <FormError message={t("formFill.run.startFailed")} /> : null}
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
          <FormFillRunReport runId={runData.id} status={runData.status} />
        </div>
      ) : null}
    </section>
  );
}
