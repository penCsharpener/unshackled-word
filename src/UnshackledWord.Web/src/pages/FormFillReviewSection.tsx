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
  type FormFillAction,
  type FormFillList,
  type FormFillRow,
  type FormFillStatus,
  type FormFillStatusFilter,
  formFillApi,
  formFillRowKey,
} from "@/lib/formFill/api";
import { FormFillReviewRow } from "./FormFillReviewRow";

const TABLE_FILTER_PATTERN = /^[A-Za-z]+(\.[A-Za-z]+)*(\.\*)?$/;

/** Empty (every table), a table id or a prefix ending in `.*`; anything else is not sent to the API. */
function isTableFilter(text: string): boolean {
  const value = text.trim();
  return value === "" || (value.length <= 80 && TABLE_FILTER_PATTERN.test(value));
}

const STATUSES: FormFillStatusFilter[] = ["proposed", "confirmed", "rejected", "all"];

interface ReviewVars {
  row: FormFillRow;
  action: FormFillAction;
  form?: string;
}

/** Moves a count between the status counters of the cached list. */
function moved(list: FormFillList, from: FormFillStatus, to: FormFillStatus): FormFillList {
  if (from === to) return list;
  return { ...list, [from]: Math.max(0, list[from] - 1), [to]: list[to] + 1 };
}

/**
 * Review list "Formen-Vorschläge" (roadmap 0037.11f) on Wartung: the forms the form-fill runs proposed, filtered by lemma, table and status, 50 per page.
 * Keyboard (focus the list): j / ↓ and k / ↑ move, Enter or c confirms, e edits (Enter saves, Esc cancels), r rejects; confirm and reject move on
 * to the next row. A row stays in the list with its new status until the filter changes. The active row and the edited row are the only state
 * held here; the rows are memoized and a change updates only the cached row it concerns.
 */
export function FormFillReviewSection() {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const [lemma, setLemma] = useState("");
  const deferredLemma = useDeferredValue(lemma);
  const [table, setTable] = useState("");
  const deferredTable = useDeferredValue(table);
  const tableValid = isTableFilter(table);
  const [status, setStatus] = useState<FormFillStatusFilter>("proposed");
  const [page, setPage] = useState(1);
  const [activeKey, setActiveKey] = useState<string | null>(null);
  const [editingKey, setEditingKey] = useState<string | null>(null);

  const queryKey = useMemo(
    () =>
      [
        "maintainer",
        "form-fill",
        "review",
        deferredLemma.trim(),
        deferredTable.trim(),
        status,
        page,
      ] as const,
    [deferredLemma, deferredTable, status, page],
  );
  const list = useQuery({
    queryKey,
    queryFn: ({ signal }) =>
      formFillApi.list({ lemma: deferredLemma, table: deferredTable, status, page }, signal),
    enabled: isTableFilter(deferredTable),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
  const data = list.data;
  const rows = data?.rows;
  const activeIndex = Math.max(0, rows?.findIndex((row) => formFillRowKey(row) === activeKey) ?? 0);
  const activeRow = rows?.[activeIndex];
  const activeRowKey = activeRow ? formFillRowKey(activeRow) : null;

  const review = useMutation({
    mutationFn: ({ row, action, form }: ReviewVars) => formFillApi.review(row, action, form),
    onSuccess: (result, { row }) => {
      queryClient.setQueryData<FormFillList>(queryKey, (previous) =>
        previous
          ? {
              ...moved(
                previous,
                row.addition.status as FormFillStatus,
                result.addition.status as FormFillStatus,
              ),
              rows: previous.rows.map((r) =>
                formFillRowKey(r) === formFillRowKey(row) ? { ...r, addition: result.addition } : r,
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

  const act = useCallback((row: FormFillRow, action: FormFillAction, form?: string) => {
    if (pendingRef.current) return;
    mutate.current({ row, action, form });
    if (action !== "edit") {
      const all = rowsRef.current ?? [];
      const index = all.findIndex((r) => formFillRowKey(r) === formFillRowKey(row));
      const next = all[index + 1];
      if (next) setActiveKey(formFillRowKey(next));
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
    if (target) setActiveKey(formFillRowKey(target));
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
    else if (key === "e") edit(formFillRowKey(activeRow));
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
    <section className="grid gap-3" data-testid="form-fill-review">
      <div className="grid gap-1">
        <h2 className="text-lg font-semibold">{t("formFill.review.title")}</h2>
        <p className="text-sm text-fg-muted">{t("formFill.review.intro")}</p>
      </div>
      <div className="flex flex-wrap items-end gap-3">
        <TextField
          size="sm"
          type="search"
          required={false}
          label={t("formFill.review.filterLemma")}
          placeholder={t("formFill.review.filterLemmaPlaceholder")}
          value={lemma}
          onChange={(value) => changeFilter(() => setLemma(value))}
        />
        <TextField
          size="sm"
          required={false}
          label={t("formFill.review.filterTable")}
          placeholder={t("formFill.review.filterTablePlaceholder")}
          value={table}
          onChange={(value) => changeFilter(() => setTable(value))}
          invalid={!tableValid}
        />
        <Select
          label={t("formFill.review.filterStatus")}
          value={status}
          onChange={(value) => changeFilter(() => setStatus(value as FormFillStatusFilter))}
          options={STATUSES.map((value) => ({
            value,
            label:
              data && value !== "all"
                ? `${t(`formFill.review.statuses.${value}`)} (${number(data[value])})`
                : t(`formFill.review.statuses.${value}`),
          }))}
        />
      </div>
      {!tableValid ? <FormError message={t("formFill.review.filterTableInvalid")} /> : null}
      {list.isError ? <FormError message={t("formFill.review.failed")} /> : null}
      {review.isError ? (
        <FormError message={describeApiError(review.error, t("formFill.review.actionFailed"))} />
      ) : null}
      {data && data.rows.length === 0 ? (
        <p className="text-sm text-fg-muted">{t("formFill.review.empty")}</p>
      ) : null}
      {data && data.rows.length > 0 ? (
        <>
          <p className="text-xs text-fg-muted">{t("formFill.review.keys")}</p>
          <ul
            // biome-ignore lint/a11y/noNoninteractiveTabindex: the list is the keyboard target of the review (j/k, Enter, e, r)
            tabIndex={0}
            aria-label={t("formFill.review.listLabel")}
            onKeyDown={onKeyDown}
            className="rounded-md border border-border focus-visible:outline-2 focus-visible:outline-accent"
          >
            {data.rows.map((row) => {
              const key = formFillRowKey(row);
              return (
                <FormFillReviewRow
                  key={key}
                  row={row}
                  active={key === activeRowKey}
                  editing={key === editingKey}
                  pending={
                    review.isPending && formFillRowKey((review.variables as ReviewVars).row) === key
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
              {t("formFill.review.previous")}
            </Button>
            <span role="status" className="tabular-nums text-fg-muted">
              {t("formFill.review.pageInfo", {
                page: number(page),
                pages: number(pages),
                total: number(data.total),
              })}
            </span>
            <Button size="sm" disabled={page >= pages} onClick={() => goToPage(page + 1)}>
              {t("formFill.review.next")}
            </Button>
          </div>
        </>
      ) : null}
    </section>
  );
}
