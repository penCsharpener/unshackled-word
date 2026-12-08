import { useQuery } from "@tanstack/react-query";
import { memo, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { ProgressBar } from "@/components/ProgressBar";
import { Select } from "@/components/Select";
import { StatTile } from "@/components/StatTile";
import { StatusBadge, type StatusTone } from "@/components/StatusBadge";
import { StrongsGermanAgentFields } from "@/components/StrongsGermanAgentFields";
import { Switch } from "@/components/Switch";
import { TextField } from "@/components/TextField";
import { agentApi } from "@/lib/agent/api";
import { useAgentChoiceOf } from "@/lib/agent/choiceStore";
import { sumEstimates } from "@/lib/agent/estimate";
import { formatCost, formatTokens } from "@/lib/agent/format";
import type { AgentRunEstimate } from "@/lib/agent/types";
import { describeApiErrors } from "@/lib/api";
import { bookName } from "@/lib/bible/books";
import { DANIEL_BOOK_ID } from "@/lib/bible/lxx";
import type { BibleStructureBook } from "@/lib/bible/types";
import type { LxxBulkBlock } from "@/lib/lxxBulk/blocks";
import { estimateBlocks } from "@/lib/lxxBulk/estimate";
import {
  type BulkJob,
  type BulkJobStatus,
  type BulkSettings,
  blockRequest,
  isJobOpen,
  lxxBulkAgentChoice,
  lxxBulkQueue,
  MAX_PARALLEL,
  useBulkQueue,
} from "@/lib/lxxBulk/queue";
import { useDebouncedValue } from "@/lib/useDebouncedValue";

const ESTIMATE_DEBOUNCE_MS = 600;
type DanielForm = "both" | "og" | "th";

/** Positive whole number from a text field, else undefined. */
const toCount = (value: string): number | undefined =>
  /^\d+$/.test(value.trim()) && Number(value) > 0 ? Number(value) : undefined;

function jobTone(status: BulkJobStatus): StatusTone {
  switch (status) {
    case "completed":
      return "ok";
    case "nothing":
    case "pending":
    case "dropped":
      return "neutral";
    case "starting":
    case "running":
      return "info";
    case "failed":
    case "error":
      return "error";
    default:
      return "warning";
  }
}

/** "Genesis 1–50" / "Ruth 3". */
function blockLabel(block: LxxBulkBlock, books: readonly BibleStructureBook[], language: string) {
  const book = books.find((b) => b.id === block.book);
  const name = book ? bookName(book, language) : String(block.book);
  return block.fromChapter === block.toChapter
    ? `${name} ${block.fromChapter}`
    : `${name} ${block.fromChapter}–${block.toChapter}`;
}

/** One block of the queue; memoized, so a poll of one run re-renders only its row. */
const JobRow = memo(function JobRow({ job, label }: { job: BulkJob; label: string }) {
  const { t, i18n } = useTranslation();
  const run = job.run;
  return (
    <li className="grid gap-1 border-b border-border py-2 text-sm" data-testid="lxx-bulk-job">
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-medium">{label}</span>
        <StatusBadge tone={jobTone(job.status)}>
          {t(`lxxBulk.progress.status.${job.status}`)}
        </StatusBadge>
        {run ? (
          <span className="tabular-nums text-fg-muted">
            {t("lxxBulk.progress.packages", {
              done: run.packagesCompleted + run.packagesFailed,
              count: run.packages,
            })}{" "}
            · {formatCost(run.costUsd, i18n.language)}
          </span>
        ) : null}
        {run && run.proposedVerses > 0 ? (
          <Link
            to={`/edit/lxx/${job.block.book}/${job.block.fromChapter}`}
            className="text-accent underline"
          >
            {t("lxxBulk.progress.review", { count: run.proposedVerses })}
          </Link>
        ) : null}
      </div>
      {run && job.status === "running" && run.packages > 0 ? (
        <ProgressBar
          value={run.packagesCompleted + run.packagesFailed}
          max={run.packages}
          label={t("lxxBulk.progress.bar", { block: label })}
          tone="info"
        />
      ) : null}
      {job.error ? <span className="text-fg-muted">{job.error}</span> : null}
      {run?.statusNote && job.status !== "running" && job.status !== "completed" ? (
        <span className="text-fg-muted">{run.statusNote}</span>
      ) : null}
    </li>
  );
});

/** Progress of the queue: summary, cancel all, the block rows. Subscribes to the queue itself. */
function BulkProgress({ books }: { books: readonly BibleStructureBook[] }) {
  const { t, i18n } = useTranslation();
  const jobs = useBulkQueue((state) => state.jobs);
  if (jobs.length === 0) return null;
  const open = jobs.some(isJobOpen);
  const done = jobs.filter((job) => !isJobOpen(job)).length;
  const problems = jobs.filter((job) =>
    ["failed", "error", "budget-exceeded"].includes(job.status),
  ).length;
  const cost = jobs.reduce((sum, job) => sum + (job.run?.costUsd ?? 0), 0);
  return (
    <section
      className="grid gap-2 rounded-md border border-border p-3"
      aria-labelledby="lxx-bulk-progress-h"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 id="lxx-bulk-progress-h" className="font-medium">
          {t("lxxBulk.progress.title")}
        </h3>
        <div className="flex gap-2">
          {open ? (
            <Button size="sm" variant="secondary" onClick={lxxBulkQueue.cancelAll}>
              {t("lxxBulk.progress.cancelAll")}
            </Button>
          ) : (
            <Button size="sm" variant="ghost" onClick={lxxBulkQueue.clear}>
              {t("lxxBulk.progress.clear")}
            </Button>
          )}
        </div>
      </div>
      <p role="status" className="text-sm">
        {t("lxxBulk.progress.summary", { done, count: jobs.length })} ·{" "}
        {t("lxxBulk.progress.cost", { cost: formatCost(cost, i18n.language) })}
        {problems > 0 ? ` · ${t("lxxBulk.progress.problems", { count: problems })}` : ""}
      </p>
      <ProgressBar
        value={done}
        max={jobs.length}
        label={t("lxxBulk.progress.title")}
        tone={problems > 0 ? "warning" : open ? "info" : "ok"}
      />
      <ul className="max-h-96 overflow-auto">
        {jobs.map((job) => (
          <JobRow key={job.id} job={job} label={blockLabel(job.block, books, i18n.language)} />
        ))}
      </ul>
    </section>
  );
}

/**
 * Bulk AI run (mode `lxx-tag`) over the chapters selected on the "LXX-Tagging" tab: one run per block, `parallel` at a time, in
 * the browser (`lib/lxxBulk/queue`). Profile/model (remembered), caps per run, open-proposal option, Daniel's text form, an
 * estimate for the whole selection (blocks with nothing to do are counted, not errors), start, and the progress list.
 */
export function LxxBulkRunCard({
  blocks,
  books,
}: {
  blocks: readonly LxxBulkBlock[];
  books: readonly BibleStructureBook[];
}) {
  const { t, i18n } = useTranslation();
  const n = (value: number) => formatTokens(value, i18n.language);
  const choice = useAgentChoiceOf(lxxBulkAgentChoice);
  const parallel = useBulkQueue((state) => state.parallel);
  const busy = useBulkQueue((state) => state.jobs.some(isJobOpen));
  const [maxTokens, setMaxTokens] = useState("");
  const [maxCost, setMaxCost] = useState("");
  const [redoOpen, setRedoOpen] = useState(false);
  const [danielForm, setDanielForm] = useState<DanielForm>("both");
  const [parallelText, setParallelText] = useState(String(parallel));
  const hasDaniel = blocks.some((block) => block.book === DANIEL_BOOK_ID);

  const settings = useMemo<BulkSettings | null>(
    () =>
      choice.profile
        ? {
            profile: choice.profile,
            ...(choice.model ? { model: choice.model } : {}),
            maxTokens: toCount(maxTokens),
            maxCostUsd: Number(maxCost) > 0 ? Number(maxCost) : undefined,
            redoOpen,
            ...(danielForm !== "both" ? { textForm: danielForm } : {}),
          }
        : null,
    [choice.profile, choice.model, maxTokens, maxCost, redoOpen, danielForm],
  );

  // The estimate ignores the caps (they only change the over-cap check below), so typing a cap does not estimate again.
  const requests = useMemo(
    () =>
      settings && blocks.length > 0
        ? blocks.map((block) =>
            blockRequest(block, { ...settings, maxTokens: undefined, maxCostUsd: undefined }),
          )
        : null,
    [settings, blocks],
  );
  const debounced = useDebouncedValue(requests, ESTIMATE_DEBOUNCE_MS);
  const estimate = useQuery({
    queryKey: ["maintainer", "lxx", "bulk-estimate", debounced],
    queryFn: ({ signal }) =>
      estimateBlocks(debounced ?? [], (body, s) => agentApi.estimate(body, s), 3, signal),
    enabled: debounced !== null && debounced.length > 0,
    retry: false,
    staleTime: 30_000,
    gcTime: 60_000,
  });
  const settled = debounced === requests && !estimate.isFetching;
  const results = settled ? estimate.data : undefined;
  const ok = results?.flatMap((r) => (r.kind === "ok" ? [r.estimate] : [])) ?? [];
  const nothing = results?.filter((r) => r.kind === "nothing").length ?? 0;
  const failed = results?.flatMap((r) => (r.kind === "error" ? [r.error] : [])) ?? [];
  const sum: AgentRunEstimate | undefined = ok.length > 0 ? sumEstimates(ok) : undefined;
  const capTokens = toCount(maxTokens);
  const capCost = Number(maxCost) > 0 ? Number(maxCost) : undefined;
  const overCap = ok.some(
    (e) =>
      (capTokens !== undefined
        ? e.estimatedTotalTokens > capTokens
        : e.maxTokens !== undefined && e.estimatedTotalTokens > e.maxTokens) ||
      (capCost !== undefined
        ? e.estimatedCostUsd > capCost
        : e.maxCostUsd !== undefined && e.estimatedCostUsd > e.maxCostUsd),
  );
  const workBlocks =
    results && settings ? blocks.filter((_, index) => results[index]?.kind !== "nothing") : [];
  const ready = settings !== null && results !== undefined && workBlocks.length > 0 && !busy;

  function start() {
    if (!ready || !settings) return;
    lxxBulkQueue.setParallel(toCount(parallelText) ?? 1);
    lxxBulkQueue.enqueue(workBlocks, settings);
  }

  return (
    <section
      className="grid gap-3 rounded-md border border-border p-3"
      aria-labelledby="lxx-bulk-run-h"
    >
      <div className="grid gap-1">
        <h3 id="lxx-bulk-run-h" className="font-medium">
          {t("lxxBulk.run.title")}
        </h3>
        <p className="text-sm text-fg-muted">{t("lxxBulk.run.intro")}</p>
      </div>
      <StrongsGermanAgentFields store={lxxBulkAgentChoice} disabled={busy} />
      <div className="flex flex-wrap items-end gap-3">
        <TextField
          label={t("lxxBulk.run.maxTokens")}
          type="number"
          min={1}
          size="sm"
          required={false}
          value={maxTokens}
          onChange={setMaxTokens}
          disabled={busy}
        />
        <TextField
          label={t("lxxBulk.run.maxCost")}
          type="number"
          min={0}
          step="any"
          size="sm"
          required={false}
          value={maxCost}
          onChange={setMaxCost}
          disabled={busy}
        />
        <TextField
          label={t("lxxBulk.run.parallel")}
          title={t("lxxBulk.run.parallelHint", { max: MAX_PARALLEL })}
          type="number"
          min={1}
          max={MAX_PARALLEL}
          size="sm"
          value={parallelText}
          invalid={toCount(parallelText) === undefined || Number(parallelText) > MAX_PARALLEL}
          onChange={(value) => {
            setParallelText(value);
            const count = toCount(value);
            // Raising it while blocks run starts more right away.
            if (count !== undefined && count <= MAX_PARALLEL) lxxBulkQueue.setParallel(count);
          }}
        />
        {hasDaniel ? (
          <Select
            label={t("lxxBulk.run.daniel")}
            size="sm"
            value={danielForm}
            onChange={(value) => setDanielForm(value as DanielForm)}
            disabled={busy}
            options={(["both", "og", "th"] as const).map((value) => ({
              value,
              label: t(`lxxBulk.run.danielForms.${value}`),
            }))}
          />
        ) : null}
      </div>
      <p className="text-xs text-fg-muted">{t("lxxBulk.run.capsHint")}</p>
      <Switch checked={redoOpen} onCheckedChange={setRedoOpen} disabled={busy}>
        {t("lxxBulk.run.redoOpen")}
      </Switch>
      <p className="text-xs text-fg-muted">{t("lxxBulk.run.redoOpenHint")}</p>

      {blocks.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("lxxBulk.run.noSelection")}</p>
      ) : settings === null ? null : results === undefined ? (
        estimate.isError ? (
          <FormError message={t("agent.dialog.estimate.failed")} />
        ) : (
          <p role="status" className="text-sm text-fg-muted">
            {t("agent.dialog.estimate.loading")}
          </p>
        )
      ) : (
        <section aria-label={t("lxxBulk.run.estimate")} className="grid gap-2">
          <div className="grid grid-cols-2 gap-2 md:grid-cols-4">
            <StatTile title={t("lxxBulk.run.runs")} value={n(workBlocks.length)} />
            <StatTile title={t("agent.dialog.estimate.verses")} value={n(sum?.verses ?? 0)} />
            <StatTile
              title={t("agent.dialog.estimate.total")}
              value={n(sum?.estimatedTotalTokens ?? 0)}
            />
            <StatTile
              title={t("agent.dialog.estimate.cost")}
              value={formatCost(sum?.estimatedCostUsd ?? 0, i18n.language)}
            />
          </div>
          <p className="text-xs text-fg-muted">{t("agent.dialog.estimate.margin")}</p>
          {nothing > 0 ? (
            <p className="text-sm text-fg-muted">{t("lxxBulk.run.nothing", { count: nothing })}</p>
          ) : null}
          {overCap ? (
            <p role="alert" className="flex items-start gap-2 text-sm font-medium">
              <StatusBadge tone="warning">{t("agent.dialog.estimate.exceedsBadge")}</StatusBadge>
              <span>{t("lxxBulk.run.overCap")}</span>
            </p>
          ) : null}
          {[...new Set(failed.flatMap((e) => describeApiErrors(e)))].map((message) => (
            <FormError key={message} message={message} />
          ))}
          {failed.length > 0 ? (
            <FormError message={t("lxxBulk.run.estimateFailed", { count: failed.length })} />
          ) : null}
          {sum?.warnings.map((warning) => (
            <span key={warning} className="text-sm text-fg-muted">
              {warning}
            </span>
          ))}
        </section>
      )}

      <div className="flex flex-wrap items-center gap-3">
        <Button variant="primary" size="sm" disabled={!ready} onClick={start}>
          {t("lxxBulk.run.start", { count: workBlocks.length })}
        </Button>
        {busy ? <span className="text-sm text-fg-muted">{t("lxxBulk.run.busy")}</span> : null}
      </div>
      <p className="text-xs text-fg-muted">{t("lxxBulk.run.reloadHint")}</p>
      <BulkProgress books={books} />
    </section>
  );
}
