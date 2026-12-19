import { memo, type ReactNode, useMemo } from "react";
import { FormChip, type FormChipProps } from "./FormChip";

export type ParadigmTableForm = Omit<FormChipProps, "lang" | "selected" | "onSelect">;

export interface ParadigmTableCell {
  columnKey: string;
  forms: ParadigmTableForm[];
}

export interface ParadigmTableRow {
  /** Stable row key; `ParadigmTableGroup` aligns rows with the same key across tables on one line. */
  key: string;
  /** Row header ("2. Sg.", "Gen."); when every row has an empty label the header column is left out. */
  label: string;
  cells: ParadigmTableCell[];
}

export interface ParadigmTableColumn {
  key: string;
  label: string;
}

export interface ParadigmTableProps {
  caption: ReactNode;
  /** Keeps the caption for screen readers only (a table without a title of its own, whose section already names it). */
  captionHidden?: boolean;
  columns: ParadigmTableColumn[];
  /** Every possible row; empty ones show "–" unless `hideEmptyRows`. */
  rows: ParadigmTableRow[];
  hideEmptyRows?: boolean;
  /** Text direction; `rtl` for Hebrew/Aramaic (the row header then sits on the right). */
  dir?: "ltr" | "rtl";
  /** Language of the forms (`grc`, `hbo`). */
  lang?: string;
  /** Screen-reader text of an empty cell. */
  emptyLabel: string;
  selectedFormId?: string | null;
  onSelectForm?: (id: string) => void;
}

const isEmpty = (row: ParadigmTableRow) => row.cells.every((cell) => cell.forms.length === 0);

interface RowProps {
  row: ParadigmTableRow;
  columns: ParadigmTableColumn[];
  withHeader: boolean;
  lang?: string;
  emptyLabel: string;
  selectedFormId?: string | null;
  onSelectForm?: (id: string) => void;
}

const ParadigmRow = memo(function ParadigmRow({
  row,
  columns,
  withHeader,
  lang,
  emptyLabel,
  selectedFormId,
  onSelectForm,
}: RowProps) {
  return (
    <tr data-row-key={row.key}>
      {withHeader ? (
        <th
          scope="row"
          className="sticky start-0 border-b border-border bg-surface px-2 py-1 text-start align-top text-xs font-medium whitespace-nowrap text-fg-muted"
        >
          <bdi>{row.label}</bdi>
        </th>
      ) : null}
      {columns.map((column) => {
        const forms = row.cells.find((cell) => cell.columnKey === column.key)?.forms ?? [];
        return (
          <td key={column.key} className="min-w-28 border-b border-border px-1 py-1 align-top">
            {forms.length === 0 ? (
              <>
                <span aria-hidden="true" className="px-1 text-border">
                  –
                </span>
                <span className="sr-only">{emptyLabel}</span>
              </>
            ) : (
              forms.map((form) => (
                <FormChip
                  key={form.id}
                  {...form}
                  lang={lang}
                  selected={selectedFormId === form.id}
                  onSelect={onSelectForm}
                />
              ))
            )}
          </td>
        );
      })}
    </tr>
  );
});

/**
 * One paradigm table (roadmap 0037.3f): caption, column headers, a sticky row header and cells of `FormChip`s. Scrolls
 * horizontally inside its own box when wider than the card. Rows carry `data-row-key` for `ParadigmTableGroup`.
 */
export function ParadigmTable({
  caption,
  captionHidden = false,
  columns,
  rows,
  hideEmptyRows = false,
  dir,
  lang,
  emptyLabel,
  selectedFormId,
  onSelectForm,
}: ParadigmTableProps) {
  const shown = useMemo(
    () => (hideEmptyRows ? rows.filter((row) => !isEmpty(row)) : rows),
    [rows, hideEmptyRows],
  );
  const withHeader = rows.some((row) => row.label !== "");
  // Each row gets only its own slice of the selection, so a change re-renders the old and the new row only.
  const rowOfSelected = selectedFormId
    ? shown.find((row) => row.cells.some((cell) => cell.forms.some((f) => f.id === selectedFormId)))
        ?.key
    : undefined;
  return (
    // `relative` keeps the absolutely positioned sr-only labels inside the scroll box (no page overflow on phones).
    <div className="relative min-w-0 max-w-full overflow-x-auto" dir={dir}>
      <table className="border-separate border-spacing-0 text-sm">
        <caption
          className={captionHidden ? "sr-only" : "pb-2 text-start font-semibold whitespace-nowrap"}
        >
          {caption}
        </caption>
        <thead>
          <tr>
            {withHeader ? <td className="border-b border-border bg-surface-muted" /> : null}
            {columns.map((column) => (
              <th
                key={column.key}
                scope="col"
                className="border-b border-border bg-surface-muted px-2 py-1 text-start text-xs font-medium whitespace-nowrap text-fg-muted"
              >
                <bdi>{column.label}</bdi>
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          {shown.map((row) => (
            <ParadigmRow
              key={row.key}
              row={row}
              columns={columns}
              withHeader={withHeader}
              lang={lang}
              emptyLabel={emptyLabel}
              selectedFormId={row.key === rowOfSelected ? selectedFormId : null}
              onSelectForm={onSelectForm}
            />
          ))}
        </tbody>
      </table>
    </div>
  );
}
