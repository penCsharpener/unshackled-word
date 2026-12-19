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
  FORM_GLOSS_PARTS_OF_SPEECH,
  type FormGlossLanguage,
  type FormGlossRunRequest,
  formGlossAgentChoice,
  formGlossApi,
  useFormGlossAgentChoice,
} from "@/lib/formGlosses/api";

const MODE = "form-gloss";
const DEFAULT_LIMIT = 20;
const MAX_LIMIT = 500;
const LANGUAGES: FormGlossLanguage[] = ["grc", "hbo", "arc"];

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
  reason: string;
}

const RejectedRow = memo(function RejectedRow({ row }: { row: RejectedRowData }) {
  return (
    <tr className="border-b border-border/50 align-top" data-testid="form-gloss-report-row">
      <td className="py-2 pr-4 pl-2">{row.lemmaKey}</td>
      <td className="py-2 pr-4 font-mono">{row.code}</td>
      <td className="py-2 text-fg-muted">{row.reason}</td>
    </tr>
  );
});

/** Report of a form-gloss run: how many glosses wait for review and the answers the validator rejected. */
export function FormGlossRunReport({ runId, status }: { runId: number; status: string }) {
  const { t, i18n } = useTranslation();
  const report = useQuery({
    queryKey: ["maintainer", "form-gloss", "runs", runId, "report", status],
    queryFn: ({ signal }) => formGlossApi.runReport(runId, signal),
    staleTime: 0,
  });
  const data = report.data;
  const rows = useMemo<RejectedRowData[]>(
    () =>
      data
        ? data.items.map((item) => ({
            key: `${item.lemmaKey}|${item.code}|${item.suffix}`,
            lemmaKey: item.lemmaKey,
            code: item.suffix ? `${item.code} ${item.suffix}` : item.code,
            reason: item.reason,
          }))
        : [],
    [data],
  );

  if (report.isError) return <FormError message={t("formGlosses.run.report.failed")} />;
  if (!data) return null;
  if (data.proposed === 0 && rows.length === 0) {
    return (
      <span className="text-fg-muted">
        {isRunActive(status) ? null : t("formGlosses.run.report.empty")}
      </span>
    );
  }
  const number = (value: number) => value.toLocaleString(i18n.language);

  return (
    <details open data-testid="form-gloss-run-report">
      <summary className="cursor-pointer font-medium">
        {t("formGlosses.run.report.title", {
          proposed: number(data.proposed),
          rejected: number(data.rejected),
        })}
      </summary>
      {rows.length > 0 ? (
        <div className="mt-2 max-h-80 overflow-auto rounded-md border border-border">
          <table className="w-full text-left text-sm">
            <thead className="sticky top-0 bg-surface">
              <tr className="border-b border-border">
                <th className="py-1 pr-4 pl-2 font-medium">{t("formGlosses.review.lemma")}</th>
                <th className="py-1 pr-4 font-medium">{t("formGlosses.review.code")}</th>
                <th className="py-1 font-medium">{t("formGlosses.run.report.reason")}</th>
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
 * Run card "Formen-Glossen" on Wartung → KI (roadmap 0037.7f): bulk AI run of mode `form-gloss` over the most frequent lemma groups
 * without gloss. Language, part of speech, group limit, "Abgelehnte erneut versuchen", profile and model (own remembered choice),
 * a dry-run estimate the start depends on, the newest run with cancel/resume, and its report. Modelled on `StrongsGermanRunCard`.
 */
export function FormGlossRunCard() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const number = (value: number) => value.toLocaleString(i18n.language);
  const choice = useFormGlossAgentChoice();
  const [language, setLanguage] = useState<FormGlossLanguage>("grc");
  const [partOfSpeech, setPartOfSpeech] = useState("verb");
  const [limitText, setLimitText] = useState(String(DEFAULT_LIMIT));
  const [includeRejected, setIncludeRejected] = useState(false);
  const [startedRunId, setStartedRunId] = useState<number>();

  const limit = parseLimit(limitText);
  const request: FormGlossRunRequest | null =
    limit !== null && choice.profile
      ? {
          language,
          limit,
          profile: choice.profile,
          ...(partOfSpeech ? { partOfSpeech } : {}),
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
    queryKey: ["maintainer", "form-gloss", "runs", "estimate", request, runData?.status ?? null],
    queryFn: ({ signal }) => formGlossApi.estimateRun(request as FormGlossRunRequest, signal),
    enabled: request !== null,
    retry: false,
    staleTime: 30_000,
    placeholderData: keepPreviousData,
  });

  const cancelRun = useCancelAgentRun();
  const resumeRun = useResumeAgentRun();
  const startRun = useMutation({
    mutationFn: (body: FormGlossRunRequest) => formGlossApi.startRun(body),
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
    <section className="grid gap-3" data-testid="form-gloss-run-card">
      <div className="grid gap-1">
        <h2 className="text-lg font-semibold">{t("formGlosses.run.title")}</h2>
        <p className="text-sm text-fg-muted">{t("formGlosses.run.intro")}</p>
      </div>
      <div className="flex flex-wrap items-end gap-3">
        <Select
          label={t("formGlosses.run.language")}
          value={language}
          onChange={(value) => setLanguage(value as FormGlossLanguage)}
          disabled={busy}
          options={LANGUAGES.map((value) => ({
            value,
            label: t(`formGlosses.run.languages.${value}`),
          }))}
        />
        <Select
          label={t("formGlosses.run.partOfSpeech")}
          value={partOfSpeech}
          onChange={setPartOfSpeech}
          disabled={busy}
          options={[
            { value: "", label: t("formGlosses.run.allParts") },
            ...FORM_GLOSS_PARTS_OF_SPEECH.map((value) => ({
              value,
              label: t(`bible.grammar.partOfSpeech.${value}`),
            })),
          ]}
        />
        <TextField
          type="number"
          size="sm"
          label={t("formGlosses.run.limit")}
          title={t("formGlosses.run.limitHint", { max: MAX_LIMIT })}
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
          title={t("formGlosses.run.includeRejectedHint")}
        >
          {t("formGlosses.run.includeRejected")}
        </Switch>
      </div>
      <StrongsGermanAgentFields disabled={busy} store={formGlossAgentChoice} />
      <div>
        <Button
          variant="primary"
          size="sm"
          disabled={!ready}
          onClick={() => {
            if (request !== null && ready) startRun.mutate(request);
          }}
        >
          {startRun.isPending ? t("agent.dialog.starting") : t("formGlosses.run.start")}
        </Button>
      </div>
      {limit === null ? (
        <span className="text-sm text-fg-muted">
          {t("formGlosses.run.limitInvalid", { max: MAX_LIMIT })}
        </span>
      ) : request === null ? null : noGroups ? (
        <span className="text-sm text-fg-muted">{t("formGlosses.run.noGroups")}</span>
      ) : estimate.isError ? (
        <FormError message={t("agent.dialog.estimate.failed")} />
      ) : estimateData ? (
        <div className="grid gap-3">
          <div className="grid grid-cols-2 gap-2 md:grid-cols-3">
            <StatTile title={t("formGlosses.run.groups")} value={number(estimateData.groups)} />
            <StatTile title={t("formGlosses.run.codes")} value={number(estimateData.codes)} />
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
      {startRun.error ? <FormError message={t("formGlosses.run.startFailed")} /> : null}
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
          <FormGlossRunReport runId={runData.id} status={runData.status} />
        </div>
      ) : null}
    </section>
  );
}
