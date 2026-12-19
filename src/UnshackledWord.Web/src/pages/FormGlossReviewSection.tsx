import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import {
  type KeyboardEvent,
  useCallback,
  useDeferredValue,
  useMemo,
  useRef,
  useState,
} from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { Select } from "@/components/Select";
import { TextField } from "@/components/TextField";
import { describeApiError } from "@/lib/api";
import {
  type FormGlossAction,
  type FormGlossList,
  type FormGlossRow,
  type FormGlossStatus,
  type FormGlossStatusFilter,
  formGlossApi,
  glossRowKey,
} from "@/lib/formGlosses/api";
import { FormGlossReviewRow } from "./FormGlossReviewRow";

const STATUSES: FormGlossStatusFilter[] = ["proposed", "confirmed", "rejected", "all"];

interface ReviewVars {
  row: FormGlossRow;
  action: FormGlossAction;
  gloss?: string;
}

/** Moves a count between the status counters of the cached list. */
function moved(list: FormGlossList, from: FormGlossStatus, to: FormGlossStatus): FormGlossList {
  if (from === to) return list;
  return { ...list, [from]: Math.max(0, list[from] - 1), [to]: list[to] + 1 };
}

/**
 * Review list "Formen-Glossen" (roadmap 0037.7f) on Wartung: the glosses of the form-gloss runs, filtered by lemma and status, 50 per page.
 * Keyboard (focus the list): j / ↓ and k / ↑ move, Enter or c confirms, e edits (Enter saves, Esc cancels), r rejects; confirm and reject move on
 * to the next row. A row stays in the list with its new status until the filter changes. The active row and the edited row are the only state
 * held here; the rows are memoized and a change updates only the cached row it concerns.
 */
export function FormGlossReviewSection() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const [lemma, setLemma] = useState("");
  const deferredLemma = useDeferredValue(lemma);
  const [status, setStatus] = useState<FormGlossStatusFilter>("proposed");
  const [page, setPage] = useState(1);
  const [activeKey, setActiveKey] = useState<string | null>(null);
  const [editingKey, setEditingKey] = useState<string | null>(null);

  const queryKey = useMemo(
    () => ["maintainer", "form-gloss", "review", deferredLemma.trim(), status, page] as const,
    [deferredLemma, status, page],
  );
  const list = useQuery({
    queryKey,
    queryFn: ({ signal }) => formGlossApi.list({ lemma: deferredLemma, status, page }, signal),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
  const data = list.data;
  const rows = data?.rows;
  const activeIndex = Math.max(0, rows?.findIndex((row) => glossRowKey(row) === activeKey) ?? 0);
  const activeRow = rows?.[activeIndex];
  const activeRowKey = activeRow ? glossRowKey(activeRow) : null;

  const review = useMutation({
    mutationFn: ({ row, action, gloss }: ReviewVars) => formGlossApi.review(row, action, gloss),
    onSuccess: (result, { row }) => {
      queryClient.setQueryData<FormGlossList>(queryKey, (previous) =>
        previous
          ? {
              ...moved(previous, row.status, result.status),
              rows: previous.rows.map((r) =>
                glossRowKey(r) === glossRowKey(row)
                  ? {
                      ...r,
                      gloss: result.gloss,
                      status: result.status,
                      source: result.source,
                      updatedAt: result.updatedAt,
                    }
                  : r,
              ),
            }
          : previous,
      );
      setEditingKey(null);
    },
  });

  // Callbacks stay stable (they read the current rows through refs), so a memoized row never re-renders because of them.
  const rowsRef = useRef(rows);
  rowsRef.current = rows;
  const mutate = useRef(review.mutate);
  mutate.current = review.mutate;
  const pendingRef = useRef(false);
  pendingRef.current = review.isPending;

  const act = useCallback((row: FormGlossRow, action: FormGlossAction, gloss?: string) => {
    if (pendingRef.current) return;
    mutate.current({ row, action, gloss });
    if (action !== "edit") {
      const all = rowsRef.current ?? [];
      const index = all.findIndex((r) => glossRowKey(r) === glossRowKey(row));
      const next = all[index + 1];
      if (next) setActiveKey(glossRowKey(next));
    }
  }, []);
  const select = useCallback((key: string) => setActiveKey(key), []);
  const edit = useCallback((key: string | null) => {
    setEditingKey(key);
    if (key) setActiveKey(key);
  }, []);

  function move(delta: number) {
    if (!rows || rows.length === 0) return;
    const index = Math.min(rows.length - 1, Math.max(0, activeIndex + delta));
    const target = rows[index];
    if (target) setActiveKey(glossRowKey(target));
  }

  function onKeyDown(event: KeyboardEvent<HTMLElement>) {
    if (event.ctrlKey || event.metaKey || event.altKey) return;
    const target = event.target as HTMLElement;
    if (["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName)) return;
    if (event.key === "Enter" && target.tagName === "BUTTON") return;
    if (editingKey !== null || !activeRow) return;
    const key = event.key.toLowerCase();
    if (key === "j" || event.key === "ArrowDown") move(1);
    else if (key === "k" || event.key === "ArrowUp") move(-1);
    else if (key === "c" || event.key === "Enter") act(activeRow, "confirm");
    else if (key === "e") edit(glossRowKey(activeRow));
    else if (key === "r") act(activeRow, "reject");
    else return;
    event.preventDefault();
  }

  function resetView() {
    setActiveKey(null);
    setEditingKey(null);
  }

  function changeFilter(change: () => void) {
    change();
    setPage(1);
    resetView();
  }

  function goToPage(next: number) {
    setPage(next);
    resetView();
  }

  const number = (value: number) => value.toLocaleString(i18n.language);
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

  return (
    <section className="grid gap-3" data-testid="form-gloss-review">
      <div className="grid gap-1">
        <h2 className="text-lg font-semibold">{t("formGlosses.review.title")}</h2>
        <p className="text-sm text-fg-muted">{t("formGlosses.review.intro")}</p>
      </div>
      <div className="flex flex-wrap items-end gap-3">
        <TextField
          size="sm"
          type="search"
          required={false}
          label={t("formGlosses.review.filterLemma")}
          placeholder={t("formGlosses.review.filterLemmaPlaceholder")}
          value={lemma}
          onChange={(value) => changeFilter(() => setLemma(value))}
        />
        <Select
          label={t("formGlosses.review.filterStatus")}
          value={status}
          onChange={(value) => changeFilter(() => setStatus(value as FormGlossStatusFilter))}
          options={STATUSES.map((value) => ({
            value,
            label:
              data && value !== "all"
                ? `${t(`formGlosses.review.statuses.${value}`)} (${number(data[value])})`
                : t(`formGlosses.review.statuses.${value}`),
          }))}
        />
      </div>
      {list.isError ? <FormError message={t("formGlosses.review.failed")} /> : null}
      {review.isError ? (
        <FormError message={describeApiError(review.error, t("formGlosses.review.actionFailed"))} />
      ) : null}
      {data && data.rows.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("formGlosses.review.empty")}</p>
      ) : null}
      {data && data.rows.length > 0 ? (
        <>
          <p className="text-xs text-fg-muted">{t("formGlosses.review.keys")}</p>
          <ul
            // biome-ignore lint/a11y/noNoninteractiveTabindex: the list is the keyboard target of the review (j/k, Enter, e, r)
            tabIndex={0}
            aria-label={t("formGlosses.review.listLabel")}
            onKeyDown={onKeyDown}
            className="rounded-md border border-border focus-visible:outline-2 focus-visible:outline-accent"
          >
            {data.rows.map((row) => {
              const key = glossRowKey(row);
              return (
                <FormGlossReviewRow
                  key={key}
                  row={row}
                  active={key === activeRowKey}
                  editing={key === editingKey}
                  pending={
                    review.isPending && glossRowKey((review.variables as ReviewVars).row) === key
                  }
                  onSelect={select}
                  onAct={act}
                  onEdit={edit}
                />
              );
            })}
          </ul>
          <div className="flex flex-wrap items-center gap-3 text-sm">
            <Button size="sm" disabled={page <= 1} onClick={() => goToPage(page - 1)}>
              {t("formGlosses.review.previous")}
            </Button>
            <span role="status" className="tabular-nums text-fg-muted">
              {t("formGlosses.review.pageInfo", {
                page: number(page),
                pages: number(pages),
                total: number(data.total),
              })}
            </span>
            <Button size="sm" disabled={page >= pages} onClick={() => goToPage(page + 1)}>
              {t("formGlosses.review.next")}
            </Button>
          </div>
        </>
      ) : null}
    </section>
  );
}
