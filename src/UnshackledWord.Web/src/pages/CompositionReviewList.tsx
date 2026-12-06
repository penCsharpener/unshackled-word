import { useQueryClient } from "@tanstack/react-query";
import { memo, useCallback, useDeferredValue, useId, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import {
  CompositionProposal,
  type CompositionProposalEditControls,
} from "@/components/CompositionProposal";
import { Dialog } from "@/components/Dialog";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Pagination } from "@/components/Pagination";
import { Select } from "@/components/Select";
import { TextField } from "@/components/TextField";
import { useAgentRuns } from "@/lib/agent/queries";
import { describeApiErrors } from "@/lib/api";
import {
  type CompositionEntry,
  type CompositionLanguage,
  type CompositionProposalsQuery,
  type CompositionReviewResult,
  compositionReviewApi,
  compositionReviewKeys,
  useCompositionProposals,
} from "@/lib/composition/reviewApi";
import { wordMatcher } from "@/lib/composition/wordFilter";
import { formatStamp } from "@/lib/format";
import { CompositionReviewDialog } from "./CompositionReviewDialog";

const PAGE_SIZE = 50;
const ALL = "all";
const LANGUAGES: readonly CompositionLanguage[] = ["greek", "hebrew", "aramaic"];

type StateFilter = typeof ALL | "new" | "replaces";

/** "Bearbeiten" of a row: the review dialog, rendered inside the row (module-level, so the prop stays stable). */
const renderEditDialog = (controls: CompositionProposalEditControls) => (
  <CompositionReviewDialog {...controls} />
);

/** Throws when a confirm or reject of one key came back without doing it (the API answers such a key with an error, this is a safety net). */
function ensureDone(result: CompositionReviewResult, key: string) {
  if (result.done.includes(key)) return;
  const skip = result.skipped.find((s) => s.key === key);
  throw new Error(skip?.reason ?? key);
}

/** The run filter; it alone subscribes to the run list (which polls while a run is active), so polling does not re-render the list. */
const RunSelect = memo(function RunSelect({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}) {
  const { t, i18n } = useTranslation();
  const runs = useAgentRuns();
  const options = [
    { value: ALL, label: t("maintainer.composition.review.allRuns") },
    ...(runs.data ?? [])
      .filter((run) => run.mode === "composition")
      .map((run) => ({
        value: String(run.id),
        label: t("maintainer.composition.review.runOption", {
          id: run.id,
          date: formatStamp(run.createdAt, i18n.language),
        }),
      })),
  ];
  return (
    <Select
      size="sm"
      label={t("maintainer.composition.review.run")}
      value={value}
      onChange={onChange}
      options={options}
    />
  );
});

/** "Alle sicheren übernehmen": every high-confidence proposal of the chosen run, after a confirm dialog. */
function BulkConfirm({
  runId,
  count,
  onDone,
}: {
  runId: number | undefined;
  /** Open proposals of the run, when the list shows exactly those. */
  count: number | undefined;
  onDone: () => void;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [result, setResult] = useState<CompositionReviewResult | null>(null);

  const run = () => {
    if (runId === undefined) return;
    setBusy(true);
    setError("");
    compositionReviewApi.confirm({ runId, confidence: "high" }).then(
      (answer) => {
        setBusy(false);
        setOpen(false);
        setResult(answer);
        onDone();
      },
      (err: unknown) => {
        setBusy(false);
        setError(
          describeApiErrors(err).join(" ") || t("maintainer.composition.review.bulk.failed"),
        );
      },
    );
  };

  return (
    <div className="grid gap-1">
      <div className="flex flex-wrap items-center gap-2">
        <Button
          size="sm"
          disabled={runId === undefined || count === 0}
          onClick={() => {
            setResult(null);
            setOpen(true);
          }}
        >
          {count === undefined
            ? t("maintainer.composition.review.bulk.button")
            : t("maintainer.composition.review.bulk.buttonCount", { count })}
        </Button>
        <span className="text-xs text-fg-muted">
          {runId === undefined
            ? t("maintainer.composition.review.bulk.needsRun")
            : t("maintainer.composition.review.bulk.hint", { id: runId })}
        </span>
      </div>
      {result ? (
        <p role="status" className="text-sm">
          {t("maintainer.composition.review.bulk.result", {
            done: result.done.length,
            skipped: result.skipped.length,
          })}
        </p>
      ) : null}
      <Dialog
        open={open}
        onClose={() => setOpen(false)}
        dismissible={!busy}
        title={t("maintainer.composition.review.bulk.title")}
        description={t("maintainer.composition.review.bulk.description", { id: runId ?? 0 })}
        footer={
          <>
            <Button variant="secondary" disabled={busy} onClick={() => setOpen(false)}>
              {t("maintainer.composition.review.bulk.cancel")}
            </Button>
            <Button disabled={busy} onClick={run}>
              {busy
                ? t("maintainer.composition.review.bulk.running")
                : t("maintainer.composition.review.bulk.confirm")}
            </Button>
          </>
        }
      >
        <p className="text-fg-muted">{t("maintainer.composition.review.bulk.warning")}</p>
        <FormError message={error} />
      </Dialog>
    </div>
  );
}

/**
 * Review list of the tab "Wortbildung" (roadmap 0034.13f): open proposals, paged, with filters language, run,
 * confidence and state; each row (`CompositionProposal variant="row"`) holds its own state, so confirming one
 * row re-renders only that row; taken and discarded rows stay dimmed until the list is loaded again.
 */
export function CompositionReviewList() {
  const { t } = useTranslation();
  const titleId = useId();
  const queryClient = useQueryClient();
  const [lang, setLang] = useState<string>(ALL);
  const [runId, setRunId] = useState<string>(ALL);
  const [confidence, setConfidence] = useState<string>(ALL);
  const [state, setState] = useState<StateFilter>(ALL);
  const [page, setPage] = useState(1);
  const [word, setWord] = useState("");
  const deferredWord = useDeferredValue(word);

  const query = useMemo<CompositionProposalsQuery>(
    () => ({
      page,
      pageSize: PAGE_SIZE,
      lang: lang === ALL ? undefined : (lang as CompositionLanguage),
      runId: runId === ALL ? undefined : Number(runId),
      confidence: confidence === ALL ? undefined : "high",
    }),
    [page, lang, runId, confidence],
  );
  const proposals = useCompositionProposals(query);
  const data = proposals.data;
  const entries = useMemo(() => {
    const match = wordMatcher(deferredWord);
    const list: CompositionEntry[] = (data?.entries ?? []).filter(
      (entry) =>
        (state === "new" ? !entry.confirmed : state === "replaces" ? !!entry.confirmed : true) &&
        (!match || match(entry)),
    );
    // Sorted by confidence (high first); the API's key order stays within one level.
    const rank = (entry: CompositionEntry) => (entry.proposed?.confidence === "high" ? 0 : 1);
    return list.sort((a, b) => rank(a) - rank(b));
  }, [data, state, deferredWord]);

  const refreshEntry = useCallback(
    (key: string) => {
      void queryClient.invalidateQueries({ queryKey: compositionReviewKeys.entry(key) });
      void queryClient.invalidateQueries({ queryKey: ["bible", "strongsSummary"] });
    },
    [queryClient],
  );
  const confirm = useCallback(
    async (key: string) => {
      ensureDone(await compositionReviewApi.confirm({ keys: [key] }), key);
      refreshEntry(key);
    },
    [refreshEntry],
  );
  const reject = useCallback(
    async (key: string) => {
      ensureDone(await compositionReviewApi.reject([key]), key);
      refreshEntry(key);
    },
    [refreshEntry],
  );
  const reload = useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: compositionReviewKeys.proposalsAll });
  }, [queryClient]);

  const changeRun = useCallback((value: string) => {
    setRunId(value);
    setPage(1);
  }, []);
  const filter = (setter: (value: string) => void) => (value: string) => {
    setter(value);
    setPage(1);
  };
  const pageCount = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  const chosenRun = runId === ALL ? undefined : Number(runId);
  const bulkCount =
    chosenRun !== undefined && lang === ALL && state === ALL ? data?.total : undefined;

  return (
    <section aria-labelledby={titleId} className="@container grid gap-3">
      <h3 id={titleId} className="font-semibold">
        {t("maintainer.composition.review.title")}
      </h3>
      <div className="flex flex-wrap items-end gap-3">
        <Select
          size="sm"
          label={t("maintainer.composition.review.language")}
          value={lang}
          onChange={filter(setLang)}
          options={[
            { value: ALL, label: t("maintainer.composition.review.all") },
            ...LANGUAGES.map((value) => ({
              value,
              label: t(`maintainer.composition.run.languages.${value}`),
            })),
          ]}
        />
        <RunSelect value={runId} onChange={changeRun} />
        <Select
          size="sm"
          label={t("maintainer.composition.review.confidence")}
          value={confidence}
          onChange={filter(setConfidence)}
          options={[
            { value: ALL, label: t("maintainer.composition.review.all") },
            { value: "high", label: t("composition.confidence.high") },
          ]}
        />
        <Select
          size="sm"
          label={t("maintainer.composition.review.state")}
          value={state}
          onChange={(value) => setState(value as StateFilter)}
          options={[
            { value: ALL, label: t("maintainer.composition.review.all") },
            { value: "new", label: t("maintainer.composition.review.stateNew") },
            { value: "replaces", label: t("maintainer.composition.review.stateReplaces") },
          ]}
        />
        <TextField
          size="sm"
          type="search"
          required={false}
          label={t("maintainer.composition.review.filter")}
          placeholder={t("maintainer.composition.review.filterPlaceholder")}
          title={t("maintainer.composition.review.filterHint")}
          value={word}
          onChange={setWord}
        />
        <Button size="sm" variant="ghost" onClick={reload}>
          {t("maintainer.composition.review.reload")}
        </Button>
      </div>
      <BulkConfirm runId={chosenRun} count={bulkCount} onDone={reload} />
      {proposals.isError ? (
        <FormError message={t("maintainer.composition.review.failed")} />
      ) : proposals.isLoading ? (
        <p className="text-fg-muted">{t("maintainer.composition.review.loading")}</p>
      ) : entries.length === 0 ? (
        <EmptyState>
          {deferredWord.trim() !== ""
            ? t("maintainer.composition.review.noMatch")
            : t("maintainer.composition.review.empty")}
        </EmptyState>
      ) : (
        <>
          <p className="text-sm text-fg-muted">
            {t("maintainer.composition.review.count", { count: data?.total ?? 0 })}
            {deferredWord.trim() !== ""
              ? ` · ${t("maintainer.composition.review.filtered", { count: entries.length })}`
              : null}
          </p>
          <ol
            className="divide-y divide-border"
            aria-label={t("maintainer.composition.review.listLabel")}
          >
            {entries.map((entry) => (
              <CompositionProposal
                key={entry.key}
                entry={entry}
                variant="row"
                onConfirm={confirm}
                onReject={reject}
                renderEdit={renderEditDialog}
              />
            ))}
          </ol>
        </>
      )}
      <Pagination page={page} pageCount={pageCount} onPageChange={setPage} />
    </section>
  );
}
