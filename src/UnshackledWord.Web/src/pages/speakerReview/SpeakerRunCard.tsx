import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { ProgressBar } from "@/components/ProgressBar";
import { StatusBadge } from "@/components/StatusBadge";
import { formatCost, formatRunScope, formatTokens } from "@/lib/agent/format";
import {
  POLL_MS,
  useAgentRun,
  useAgentRuns,
  useCancelAgentRun,
  useResumeAgentRun,
} from "@/lib/agent/queries";
import { type AgentRun, canResumeRun, isRunActive, runTone } from "@/lib/agent/types";
import { describeApiErrors } from "@/lib/api";
import { bookName } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import { formatStamp } from "@/lib/format";
import { SPEAKER_RUN_MODE, speakerAiApi, speakerAiKeys } from "@/lib/speakerAi/api";
import { ResumeForm } from "../agent/AgentRunsSection";
import { SpeakerRunDialog } from "./SpeakerRunDialog";
import { SpeakerRunReport } from "./SpeakerRunReport";

/** The counts the finished run writes in front of its note (English); the report below says the same. */
const NOTE_COUNTS =
  /^(Proposed \d+ speeches in \d+ passages, \d+ unknown, \d+ refused, \d+ passages not answered\.|Calibrated \d+ of \d+ verses: [\d.,]+ % agreement, [\d.,]+ % unknown, (not )?passed, \d+ passages not answered\.)\s*/;

/** Progress, cancel, resume and report of one run; the report is polled beside the run for the passage counts. */
function SpeakerRunStatus({ run }: { run: AgentRun }) {
  const { t, i18n } = useTranslation();
  const books = useBibleStructure().data;
  const active = isRunActive(run.status);
  const report = useQuery({
    queryKey: speakerAiKeys.report(run.id),
    queryFn: ({ signal }) => speakerAiApi.runReport(run.id, signal),
    refetchInterval: active ? POLL_MS : false,
    staleTime: 0,
  });
  const cancel = useCancelAgentRun();
  const resume = useResumeAgentRun();
  const [capForm, setCapForm] = useState(false);
  const data = report.data;
  // without the report (running, not loaded) the note stays whole
  const note = data && !active ? run.statusNote?.replace(NOTE_COUNTS, "") : run.statusNote;
  const name = (id: number) => {
    const book = books?.find((b) => b.id === id);
    return book ? bookName(book, i18n.language) : `#${id}`;
  };
  const error = cancel.isError
    ? describeApiErrors(cancel.error)[0] || t("agent.runs.cancelFailed")
    : resume.isError
      ? describeApiErrors(resume.error)[0] || t("agent.runs.resumeFailed")
      : "";

  return (
    <div
      className="grid gap-3 rounded-md border border-border p-3 text-sm"
      data-testid="speaker-run"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex flex-wrap items-center gap-2">
          <StatusBadge tone={runTone(run.status)}>
            {run.status === "budget-exceeded"
              ? t("speakerReview.ai.capReached")
              : t(`agent.status.${run.status}`)}
          </StatusBadge>
          <span>
            {data ? t(`speakerReview.ai.selections.${data.selection}`) : null}
            {data?.selection === "calibration"
              ? null
              : `${data ? " · " : ""}${formatRunScope(run.scope, t, name)}`}
          </span>
        </div>
        <span className="text-fg-muted">
          #{run.id} · {run.model} · {formatStamp(run.createdAt, i18n.language)}
        </span>
      </div>
      {active ? (
        <ProgressBar
          label={t("speakerReview.ai.progressLabel")}
          value={data?.answered ?? 0}
          max={data?.passages ?? 0}
          valueText={
            data
              ? t("speakerReview.ai.progress", { done: data.answered, total: data.passages })
              : undefined
          }
        />
      ) : null}
      <p className="tabular-nums text-fg-muted">
        {t("agent.runs.tokensCell", {
          input: formatTokens(run.inputTokens, i18n.language),
          output: formatTokens(run.outputTokens, i18n.language),
        })}{" "}
        ·{" "}
        {run.estimatedCostUsd === undefined
          ? t("speakerReview.ai.estimate.noPrice")
          : formatCost(run.costUsd, i18n.language)}
      </p>
      {note ? <p className="break-words text-fg-muted">{note}</p> : null}
      <div className="flex flex-wrap gap-2 empty:hidden">
        {active ? (
          <Button size="sm" disabled={cancel.isPending} onClick={() => cancel.mutate(run.id)}>
            {t("agent.runs.cancel")}
          </Button>
        ) : null}
        {canResumeRun(run.status) && !capForm ? (
          <Button
            size="sm"
            disabled={resume.isPending}
            onClick={() =>
              run.status === "budget-exceeded" ? setCapForm(true) : resume.mutate({ id: run.id })
            }
          >
            {t("agent.runs.resume")}
          </Button>
        ) : null}
      </div>
      {capForm && canResumeRun(run.status) ? (
        <ResumeForm run={run} onDone={() => setCapForm(false)} />
      ) : null}
      <FormError message={error} />
      {report.isError ? <FormError message={t("speakerReview.ai.report.failed")} /> : null}
      {data && !active ? <SpeakerRunReport report={data} books={books} /> : null}
    </div>
  );
}

/**
 * Newest `speaker-tag` run and the button that opens the start dialog (roadmap 0041.8f). It polls, so the list
 * (`SpeakerAiList`) is its sibling, never its child.
 */
export function SpeakerRunCard() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [startedId, setStartedId] = useState(0);
  const runs = useAgentRuns();
  const latestId = runs.data?.find((r) => r.mode === SPEAKER_RUN_MODE)?.id ?? 0;
  const runId = Math.max(startedId, latestId) || null;
  const run = useAgentRun(runId).data;

  // once per end of a run: everything of the AI tab is stale then
  const watched = useRef<{ id: number; active: boolean }>(undefined);
  useEffect(() => {
    if (!run) return;
    const active = isRunActive(run.status);
    if (watched.current?.id === run.id && watched.current.active && !active) {
      void queryClient.invalidateQueries({ queryKey: speakerAiKeys.all });
    }
    watched.current = { id: run.id, active };
  }, [run, queryClient]);

  return (
    <section className="grid gap-3" aria-labelledby="speaker-run-title">
      <h2 id="speaker-run-title" className="text-lg font-semibold">
        {t("speakerReview.ai.runTitle")}
      </h2>
      {/* one button in one place: the dialog gives the focus back to it */}
      <div>
        <Button variant="primary" size="sm" onClick={() => setOpen(true)}>
          {t("speakerReview.ai.start")}
        </Button>
      </div>
      {runs.isError ? <FormError message={t("agent.runs.loadFailed")} /> : null}
      {runs.isSuccess && runId === null ? (
        <EmptyState>{t("speakerReview.ai.never")}</EmptyState>
      ) : null}
      {runs.isPending || (runId !== null && !run) ? (
        <p role="status" className="text-sm text-fg-muted">
          {t("speakerReview.loading")}
        </p>
      ) : null}
      {run ? <SpeakerRunStatus key={run.id} run={run} /> : null}
      {open ? <SpeakerRunDialog onClose={() => setOpen(false)} onStarted={setStartedId} /> : null}
    </section>
  );
}
