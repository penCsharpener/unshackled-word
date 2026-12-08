import {
  type KeyboardEvent,
  memo,
  type ReactNode,
  useCallback,
  useId,
  useMemo,
  useRef,
  useState,
} from "react";
import { heatLevel } from "@/lib/quality/checks";
import { taggingLayers } from "@/lib/quality/tagging";
import { Button } from "./Button";

export interface HeatCell {
  key: string;
  /** Short label inside the cell (matrix) and in the screen-reader table. */
  label: string;
  value: number;
  /** Denominator in `share` and `tagging` mode. */
  total?: number;
  /** Tooltip and accessible name of the cell. */
  title: string;
  /** Mode `tagging`: words tagged by the AI (not confirmed) and confirmed words, both out of `total`. */
  parts?: { ai: number; confirmed: number };
}

export interface HeatRow {
  key: string;
  label: ReactNode;
  /** Plain text for the screen-reader table and the row toggle; defaults to `label` if a string. */
  text?: string;
  cells: HeatCell[];
}

export type HeatmapMode = "share" | "count" | "tagging";

export interface CoverageHeatmapProps {
  title: ReactNode;
  rows: HeatRow[];
  /** Column headers of a matrix (cells in `rows` follow this order). Chapter grids have none. */
  columns?: { key: string; label: string }[];
  /**
   * `share` colours `value / total` (0-1), `count` colours `value`; `tagging` mixes surface (untagged), yellow (AI) and
   * green (confirmed) by the word shares of `cell.parts` (see `taggingLayers`), every cell with a border.
   */
  mode: HeatmapMode;
  /** Lower bounds of levels 1-5 (not used by `tagging`). */
  scale?: readonly number[];
  legend?: ReactNode;
  /** Mode `tagging`: labels of the three legend swatches. */
  legendParts?: { none: string; ai: string; confirmed: string };
  onSelectCell?: (rowKey: string, cellKey: string) => void;
  selected?: { rowKey: string; cellKey: string } | null;
  /**
   * Several selected cells (keys from `heatKey`); every cell becomes a toggle (`aria-pressed`). Without it, `tagging` cells are plain
   * buttons (navigation), the other modes mark the single `selected` cell.
   */
  selection?: ReadonlySet<string>;
  /** Makes the row labels toggle buttons (whole book); `aria-pressed` is mixed while only some cells of the row are selected. */
  onSelectRow?: (rowKey: string) => void;
  /** Accessible name of a row toggle (default: the row text). */
  rowToggleLabel?: (row: HeatRow) => string;
  /** Outlined cells (e.g. combinations that should not occur). */
  outlined?: (rowKey: string, cellKey: string) => boolean;
  /** Prints `cell.label` inside the cells (matrices). */
  showLabels?: boolean;
  /** Caption of the screen-reader table. */
  tableCaption?: string;
}

/** Key of a cell in `selection`. */
export const heatKey = (rowKey: string, cellKey: string): string => `${rowKey}\u0000${cellKey}`;

const LEVEL_CLASSES = [
  "bg-heat-0 text-fg",
  "bg-heat-1 text-fg",
  "bg-heat-2 text-fg",
  "bg-heat-3 text-accent-fg",
  "bg-heat-4 text-accent-fg",
  "bg-heat-5 text-accent-fg",
] as const;

// Spelled out so Tailwind generates them: opacity steps 0..10 of the two tagging layers.
const AI_LAYER = [
  "",
  "bg-tag-ai/10",
  "bg-tag-ai/20",
  "bg-tag-ai/30",
  "bg-tag-ai/40",
  "bg-tag-ai/50",
  "bg-tag-ai/60",
  "bg-tag-ai/70",
  "bg-tag-ai/80",
  "bg-tag-ai/90",
  "bg-tag-ai",
] as const;
const OK_LAYER = [
  "",
  "bg-tag-ok/10",
  "bg-tag-ok/20",
  "bg-tag-ok/30",
  "bg-tag-ok/40",
  "bg-tag-ok/50",
  "bg-tag-ok/60",
  "bg-tag-ok/70",
  "bg-tag-ok/80",
  "bg-tag-ok/90",
  "bg-tag-ok",
] as const;

function levelOf(cell: HeatCell, mode: "share" | "count", scale: readonly number[]): number {
  const value = mode === "share" ? (cell.total ? cell.value / cell.total : 0) : cell.value;
  return heatLevel(value, scale);
}

interface CellProps {
  rowKey: string;
  cell: HeatCell;
  rowIndex: number;
  cellIndex: number;
  colour: string;
  tagging: boolean;
  compact: boolean;
  showLabel: boolean;
  tabbable: boolean;
  /** undefined = not a toggle. */
  pressed: boolean | undefined;
  highlighted: boolean;
  isOutlined: boolean;
  onKey: (event: KeyboardEvent, rowIndex: number, cellIndex: number) => void;
  onFocusCell: (key: string) => void;
  onPick: (rowKey: string, cellKey: string) => void;
}

/** One cell; memoized, so a selection or focus change re-renders only the cells whose state changed. */
const HeatmapCell = memo(function HeatmapCell({
  rowKey,
  cell,
  rowIndex,
  cellIndex,
  colour,
  tagging,
  compact,
  showLabel,
  tabbable,
  pressed,
  highlighted,
  isOutlined,
  onKey,
  onFocusCell,
  onPick,
}: CellProps) {
  const layers =
    tagging && cell.parts
      ? taggingLayers(cell.total ?? 0, cell.parts.ai, cell.parts.confirmed)
      : null;
  return (
    <Button
      variant="inline"
      title={cell.title}
      aria-label={cell.title}
      aria-pressed={pressed}
      tabIndex={tabbable ? 0 : -1}
      onKeyDown={(event) => onKey(event, rowIndex, cellIndex)}
      onFocus={() => onFocusCell(heatKey(rowKey, cell.key))}
      onClick={() => onPick(rowKey, cell.key)}
      className={`relative flex items-center justify-center overflow-hidden rounded-sm text-xs tabular-nums ${
        compact ? "size-5" : "size-10"
      } ${colour} ${highlighted ? "outline-2 outline-focus" : ""} ${
        isOutlined ? "border-2 border-dashed border-fg" : ""
      }`}
      data-pos={`${rowIndex}-${cellIndex}`}
    >
      {layers ? (
        <>
          {layers.ai > 0 ? (
            <span aria-hidden="true" className={`absolute inset-0 ${AI_LAYER[layers.ai]}`} />
          ) : null}
          {layers.ok > 0 ? (
            <span aria-hidden="true" className={`absolute inset-0 ${OK_LAYER[layers.ok]}`} />
          ) : null}
        </>
      ) : null}
      {showLabel ? cell.label : null}
    </Button>
  );
});

/**
 * Grid of coloured, button-based cells. One tab stop: arrow keys move between cells, Enter selects.
 * Colour is never the only carrier: every cell has a title and the screen-reader table lists all values.
 */
export function CoverageHeatmap({
  title,
  rows,
  columns,
  mode,
  scale = [],
  legend,
  legendParts,
  onSelectCell,
  selected = null,
  selection,
  onSelectRow,
  rowToggleLabel,
  outlined,
  showLabels = false,
  tableCaption,
}: CoverageHeatmapProps) {
  const headingId = useId();
  const grid = useRef<HTMLDivElement>(null);
  const firstRow = rows.find((row) => row.cells.length > 0);
  const [active, setActive] = useState<string | null>(null);
  const firstKey = firstRow?.cells[0] ? heatKey(firstRow.key, firstRow.cells[0].key) : null;
  const activeKey = active ?? firstKey;

  // Stable handlers for the memoized cells; they read the latest rows and callback through refs.
  const rowsRef = useRef(rows);
  rowsRef.current = rows;
  const pickRef = useRef(onSelectCell);
  pickRef.current = onSelectCell;

  const onPick = useCallback((rowKey: string, cellKey: string) => {
    pickRef.current?.(rowKey, cellKey);
  }, []);

  const onKey = useCallback((event: KeyboardEvent, rowIndex: number, cellIndex: number) => {
    const deltas: Record<string, [number, number]> = {
      ArrowLeft: [0, -1],
      ArrowRight: [0, 1],
      ArrowUp: [-1, 0],
      ArrowDown: [1, 0],
    };
    const delta = deltas[event.key];
    if (!delta) return;
    event.preventDefault();
    const all = rowsRef.current;
    const focusCell = (r: number, c: number) => {
      const row = all[r];
      const cell = row?.cells[c];
      if (!row || !cell) return;
      setActive(heatKey(row.key, cell.key));
      grid.current?.querySelector<HTMLElement>(`[data-pos="${r}-${c}"]`)?.focus();
    };
    const [dr, dc] = delta;
    if (dr === 0) {
      focusCell(rowIndex, cellIndex + dc);
      return;
    }
    // Rows of different length (chapter counts): clamp to the last cell of the target row.
    let target = rowIndex + dr;
    while (all[target] && all[target]?.cells.length === 0) target += dr;
    const targetRow = all[target];
    if (targetRow) focusCell(target, Math.min(cellIndex, targetRow.cells.length - 1));
  }, []);

  const compact = !showLabels;
  const tagging = mode === "tagging";
  const toggles = selection !== undefined;

  const rowStates = useMemo(() => {
    if (!selection || !onSelectRow) return null;
    return new Map(
      rows.map((row) => {
        const count = row.cells.filter((cell) => selection.has(heatKey(row.key, cell.key))).length;
        const state: boolean | "mixed" =
          count === 0 ? false : count === row.cells.length ? true : "mixed";
        return [row.key, state] as const;
      }),
    );
  }, [rows, selection, onSelectRow]);

  const rowText = (row: HeatRow) =>
    row.text ?? (typeof row.label === "string" ? row.label : row.key);

  return (
    <section aria-labelledby={headingId} className="grid gap-3">
      <h3 id={headingId} className="text-sm font-medium text-fg">
        {title}
      </h3>
      {/* with column headers the rows do not wrap; wide matrices (M3: 30 columns) scroll sideways */}
      <div className={columns ? "overflow-x-auto pb-2" : undefined}>
        <div ref={grid} className={`grid gap-2 ${columns ? "w-max min-w-full" : ""}`}>
          {columns ? (
            <div className="flex gap-1 pl-0 text-xs text-fg-muted @2xl:pl-35" aria-hidden="true">
              {columns.map((column) => (
                <span key={column.key} className="w-10 shrink-0 truncate text-center">
                  {column.label}
                </span>
              ))}
            </div>
          ) : null}
          {rows.map((row, rowIndex) => (
            <div
              key={row.key}
              className="flex flex-col gap-1 @2xl:flex-row @2xl:items-center @2xl:gap-3"
            >
              {rowStates ? (
                <Button
                  variant="ghost"
                  size="sm"
                  aria-pressed={rowStates.get(row.key) ?? false}
                  aria-label={rowToggleLabel ? rowToggleLabel(row) : rowText(row)}
                  title={rowToggleLabel ? rowToggleLabel(row) : undefined}
                  onClick={() => onSelectRow?.(row.key)}
                  className="shrink-0 justify-start text-left @2xl:w-32 @2xl:truncate"
                >
                  {row.label}
                </Button>
              ) : (
                <span className="shrink-0 text-sm text-fg @2xl:w-32 @2xl:truncate">
                  {row.label}
                </span>
              )}
              <div className={`flex gap-1 ${columns ? "" : "flex-wrap"}`}>
                {row.cells.map((cell, cellIndex) => {
                  const key = heatKey(row.key, cell.key);
                  const isSelected = toggles
                    ? selection.has(key)
                    : selected?.rowKey === row.key && selected.cellKey === cell.key;
                  return (
                    <HeatmapCell
                      key={cell.key}
                      rowKey={row.key}
                      cell={cell}
                      rowIndex={rowIndex}
                      cellIndex={cellIndex}
                      colour={
                        mode === "tagging"
                          ? "border border-border bg-surface text-fg"
                          : (LEVEL_CLASSES[levelOf(cell, mode, scale)] ?? LEVEL_CLASSES[0])
                      }
                      tagging={tagging}
                      compact={compact}
                      showLabel={showLabels}
                      tabbable={key === activeKey}
                      pressed={toggles || (onSelectCell && !tagging) ? isSelected : undefined}
                      highlighted={isSelected}
                      isOutlined={outlined?.(row.key, cell.key) ?? false}
                      onKey={onKey}
                      onFocusCell={setActive}
                      onPick={onPick}
                    />
                  );
                })}
              </div>
            </div>
          ))}
        </div>
      </div>
      {legend || legendParts ? (
        <div className="flex flex-wrap items-center gap-2 text-xs text-fg-muted">
          {legend ? <span>{legend}</span> : null}
          {tagging ? (
            legendParts ? (
              <span className="flex flex-wrap items-center gap-3">
                <span className="flex items-center gap-1">
                  <span
                    aria-hidden="true"
                    className="size-3 rounded-sm border border-border bg-surface"
                  />
                  {legendParts.none}
                </span>
                <span className="flex items-center gap-1">
                  <span
                    aria-hidden="true"
                    className="size-3 rounded-sm border border-border bg-tag-ai"
                  />
                  {legendParts.ai}
                </span>
                <span className="flex items-center gap-1">
                  <span
                    aria-hidden="true"
                    className="size-3 rounded-sm border border-border bg-tag-ok"
                  />
                  {legendParts.confirmed}
                </span>
              </span>
            ) : null
          ) : (
            <span aria-hidden="true" className="flex gap-1">
              {LEVEL_CLASSES.map((classes) => (
                <span key={classes} className={`size-3 rounded-sm ${classes.split(" ")[0]}`} />
              ))}
            </span>
          )}
        </div>
      ) : null}
      {/* the clipping wrapper keeps the wide table from widening the page */}
      <div className="sr-only">
        <table>
          {tableCaption ? <caption>{tableCaption}</caption> : null}
          <tbody>
            {rows.map((row) => (
              <tr key={row.key}>
                <th scope="row">{rowText(row)}</th>
                {row.cells.map((cell) => (
                  <td key={cell.key}>{cell.title}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
