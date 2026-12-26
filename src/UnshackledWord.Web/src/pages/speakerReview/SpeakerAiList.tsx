import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Pagination, pageCountOf } from "@/components/Pagination";
import { useAgentRuns } from "@/lib/agent/queries";
import { isRunActive } from "@/lib/agent/types";
import { describeApiError } from "@/lib/api";
import { useBibleStructure } from "@/lib/bible/queries";
import type { BibleStructureBook } from "@/lib/bible/types";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import {
  SPEAKER_CONFIDENCES,
  SPEAKER_PROPOSAL_PAGE_SIZE,
  SPEAKER_REVIEW_STATES,
  SPEAKER_RUN_MODE,
  type SpeakerDecision,
  type SpeakerProposalFilter,
  type SpeakerRunProposal,
  speakerAiApi,
  speakerAiKeys,
} from "@/lib/speakerAi/api";
import { refreshAfterDecision, type SpeakerDecisionOutcome, shareById } from "./aiReview";
import { SpeakerAiFilters } from "./SpeakerAiFilters";
import { SpeakerAiRow } from "./SpeakerAiRow";
import { firstWordOf, passageLabel } from "./shared";

const NOTHING: ReadonlySet<number> = new Set();

/** While a run is active new answers do not move the rows; this loads them on request. */
function LoadNew() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const active = useAgentRuns().data?.some(
    (r) => r.mode === SPEAKER_RUN_MODE && isRunActive(r.status),
  );
  if (!active) return null;
  return (
    <div>
      <Button
        size="sm"
        onClick={() => void queryClient.invalidateQueries({ queryKey: speakerAiKeys.proposals })}
      >
        {t("speakerReview.ai.list.loadNew")}
      </Button>
    </div>
  );
}

/** Nothing to show: says why, and nothing where the run card already does ("never a run"). */
function Empty({ filter }: { filter: SpeakerProposalFilter }) {
  const { t } = useTranslation();
  const runs = useAgentRuns();
  if (filter.bibleBookId || filter.runId || filter.confidence) {
    return <EmptyState>{t("speakerReview.ai.list.emptyFiltered")}</EmptyState>;
  }
  if (filter.state !== "pending") {
    return <EmptyState>{t(`speakerReview.ai.list.empty.${filter.state}`)}</EmptyState>;
  }
  if (!runs.data?.some((r) => r.mode === SPEAKER_RUN_MODE)) return null;
  return <EmptyState>{t("speakerReview.ai.list.empty.pending")}</EmptyState>;
}

interface Notice {
  text: string;
  failures: { id: number; text: string }[];
}

function filterOf(params: URLSearchParams): SpeakerProposalFilter {
  return {
    state: SPEAKER_REVIEW_STATES.find((s) => s === params.get("state")) ?? "pending",
    bibleBookId: Number(params.get("book")) || undefined,
    runId: Number(params.get("run")) || undefined,
    confidence: SPEAKER_CONFIDENCES.find((c) => c === params.get("confidence")),
    page: Math.max(1, Number(params.get("page")) || 1),
  };
}

function referenceOf(
  item: SpeakerRunProposal,
  books: readonly BibleStructureBook[] | undefined,
  language: string,
) {
  const verses = item.words.map((w) => w.verse);
  return passageLabel(
    books,
    language,
    item.bibleBookId,
    item.chapter,
    Math.min(...verses),
    Math.max(...verses),
  );
}

/** The answers of the AI to review (roadmap 0041.8g): filters, selection, several at once, pages. */
export function SpeakerAiList() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const [params, setParams] = useSearchParams();
  const filter = filterOf(params);
  const filterKey = JSON.stringify(filter);
  const books = useBibleStructure().data;
  const { level } = useReaderLevel();
  const list = useQuery({
    queryKey: speakerAiKeys.proposalPage(filter),
    queryFn: ({ signal }) => speakerAiApi.proposals(filter, signal),
    placeholderData: keepPreviousData,
    structuralSharing: shareById,
    staleTime: 0,
    // rows must not move by themselves while a run stores answers
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  });
  const data = list.data;
  const [selection, setSelection] = useState({ key: filterKey, ids: NOTHING });
  const [notice, setNotice] = useState<Notice>();
  const [confirm, setConfirm] = useState(false);
  const rootRef = useRef<HTMLElement>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const current = useRef({ books, language: i18n.language, t });
  current.current = { books, language: i18n.language, t };
  const currentKey = useRef(filterKey);
  currentKey.current = filterKey;

  // the selection belongs to one page of one filter
  if (selection.key !== filterKey) {
    setSelection({ key: filterKey, ids: NOTHING });
    setNotice(undefined);
  }
  const selectable = data?.proposals.filter((p) => p.state === "pending" && !p.stale) ?? [];
  const chosen =
    selection.key === filterKey ? selectable.filter((p) => selection.ids.has(p.id)) : [];

  const onSelect = useCallback((id: number, selected: boolean) => {
    setSelection((before) => {
      const ids = new Set(before.key === currentKey.current ? before.ids : NOTHING);
      if (selected) ids.add(id);
      else ids.delete(id);
      return { key: currentKey.current, ids };
    });
  }, []);

  const onDone = useCallback(({ action, items, results }: SpeakerDecisionOutcome) => {
    const { books, language, t } = current.current;
    const ok = results.filter((r) => r.status === "ok").length;
    const failures = results.flatMap((r) => {
      const item = items.find((i) => i.id === r.id);
      if (r.status === "ok" || !item) return [];
      const why = t(`speakerReview.ai.list.results.${r.status}`);
      const reference = referenceOf(item, books, language);
      const speech = t("speakerReview.ai.list.speech", { reference, word: firstWordOf(item) });
      return [{ id: r.id, text: `${speech}: ${why}` }];
    });
    setNotice({
      text:
        results.length > 1
          ? t(`speakerReview.ai.list.done.${action}Many`, { ok, failed: failures.length })
          : ok
            ? t(`speakerReview.ai.list.done.${action}`)
            : "",
      failures,
    });
    setSelection((before) => ({ key: before.key, ids: NOTHING }));

    // the focus goes to the row after the ones that leave the list, else to the heading
    const leaving = new Set(results.filter((r) => r.status !== "stale").map((r) => r.id));
    const rows = [...(rootRef.current?.querySelectorAll<HTMLElement>("li[data-ai-row]") ?? [])];
    const idOf = (row: HTMLElement) => Number(row.dataset.aiRow);
    const at = rows.findIndex((row) => results.some((r) => r.id === idOf(row)));
    const next = rows.slice(Math.max(at, 0)).find((row) => !leaving.has(idOf(row)));
    const target = next?.querySelector<HTMLElement>("[data-row-link]") ?? headingRef.current;
    target?.focus();
  }, []);

  const several = useMutation({
    mutationFn: ({ items, action }: { items: SpeakerRunProposal[]; action: "accept" | "reject" }) =>
      speakerAiApi.decide({ ids: items.map((i) => i.id), action } satisfies SpeakerDecision),
    onSuccess: (answer, { items, action }) => {
      refreshAfterDecision(queryClient, items);
      onDone({ action, items, results: answer.results });
    },
    onError: () => void queryClient.invalidateQueries({ queryKey: speakerAiKeys.proposals }),
  });

  const pageCount = data ? pageCountOf(data.total, SPEAKER_PROPOSAL_PAGE_SIZE) : 1;
  const setPage = useCallback(
    (page: number, replace = false) =>
      setParams(
        (next) => {
          next.set("page", String(page));
          return next;
        },
        { replace },
      ),
    [setParams],
  );
  // the last page lost its rows
  const beyond = data && !list.isPlaceholderData && filter.page > pageCount;
  useEffect(() => {
    if (beyond) setPage(pageCount, true);
  }, [beyond, pageCount, setPage]);

  const all = selectable.length > 0 && chosen.length === selectable.length;

  return (
    <section ref={rootRef} className="flex flex-col gap-3" aria-labelledby="speaker-ai-list-title">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <h2
          id="speaker-ai-list-title"
          ref={headingRef}
          tabIndex={-1}
          className="text-lg font-semibold"
        >
          {t("speakerReview.ai.list.title")}
        </h2>
        {data && (
          <span className="text-sm text-fg-muted">
            {t("speakerReview.count", { count: data.pending })}
          </span>
        )}
      </div>
      <SpeakerAiFilters
        filter={filter}
        books={books}
        onChange={(key, value) =>
          setParams((next) => {
            if (value) next.set(key, value);
            else next.delete(key);
            next.delete("page");
            return next;
          })
        }
      />
      <LoadNew />
      <div role="status" className="text-sm empty:hidden">
        {notice?.text && <p>{notice.text}</p>}
        {notice && notice.failures.length > 0 && (
          <ul>
            {notice.failures.map((f) => (
              <li key={f.id}>{f.text}</li>
            ))}
          </ul>
        )}
      </div>
      <FormError
        message={
          several.isError ? describeApiError(several.error, t("speakerReview.actionError")) : ""
        }
      />
      {list.isError && (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <p>{t("speakerReview.loadError")}</p>
          <Button size="sm" onClick={() => void list.refetch()}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      {!data && !list.isError && (
        <p role="status" className="text-sm text-fg-muted">
          {t("speakerReview.loading")}
        </p>
      )}
      {data && data.total === 0 && <Empty filter={filter} />}
      {selectable.length > 0 && (
        <div className="flex flex-wrap items-center gap-x-3 gap-y-2 text-sm">
          <label className="flex items-center gap-2">
            <input
              type="checkbox"
              className="size-4 accent-accent"
              checked={all}
              ref={(box) => {
                if (box) box.indeterminate = !all && chosen.length > 0;
              }}
              onChange={() =>
                setSelection({
                  key: filterKey,
                  ids: all ? NOTHING : new Set(selectable.map((p) => p.id)),
                })
              }
            />
            {t("speakerReview.ai.list.selectPage")}
          </label>
          <span className="tabular-nums text-fg-muted">
            {t("speakerReview.ai.list.selected", { count: chosen.length })}
          </span>
          <Button
            variant="primary"
            size="sm"
            disabled={chosen.length === 0 || several.isPending}
            onClick={() => several.mutate({ items: chosen, action: "accept" })}
          >
            {t("speakerReview.ai.list.acceptSelected")}
          </Button>
          <Button
            size="sm"
            disabled={chosen.length === 0 || several.isPending}
            onClick={() => {
              if (chosen.length > 1) setConfirm(true);
              else several.mutate({ items: chosen, action: "reject" });
            }}
          >
            {t("speakerReview.ai.list.rejectSelected")}
          </Button>
        </div>
      )}
      {data && data.proposals.length > 0 && (
        <ul className="grid gap-3">
          {data.proposals.map((item) => (
            <SpeakerAiRow
              key={item.id}
              item={item}
              speakers={data.speakers}
              books={books}
              level={level}
              selected={selection.key === filterKey && selection.ids.has(item.id)}
              onSelect={onSelect}
              onDone={onDone}
            />
          ))}
        </ul>
      )}
      {data && data.total > 0 && (
        <Pagination page={filter.page} pageCount={pageCount} onPageChange={(p) => setPage(p)} />
      )}
      {confirm && (
        <Dialog
          open
          onClose={() => setConfirm(false)}
          title={t("speakerReview.ai.list.confirmTitle", { count: chosen.length })}
          footer={
            <>
              <Button size="sm" onClick={() => setConfirm(false)}>
                {t("speakerReview.cancel")}
              </Button>
              <Button
                variant="primary"
                size="sm"
                onClick={() => {
                  setConfirm(false);
                  several.mutate({ items: chosen, action: "reject" });
                }}
              >
                {t("speakerReview.ai.list.rejectSelected")}
              </Button>
            </>
          }
        >
          <p className="text-sm">{t("speakerReview.ai.list.confirmText")}</p>
        </Dialog>
      )}
    </section>
  );
}
