import type { ReactNode, Ref } from "react";
import { useTranslation } from "react-i18next";
import { useLightTheme } from "@/lib/bible/lightSurfaces";
import type { ReaderColumnsState, ReaderSide, StudyTool } from "@/lib/bible/readerLayout";
import { publishHeight } from "@/lib/publishHeight";
import { Tabs } from "./Tabs";

const publishStripHeight = publishHeight("--reader-strip-h");

export interface ReaderColumn {
  /** Tools of the column that the chapter has, in the order of the tabs. */
  tools: readonly StudyTool[];
  active: StudyTool;
  onChange: (tool: StudyTool) => void;
  /** Below the tabs: options and status of the active tool. */
  children: ReactNode;
  /** Content that belongs to no verse row: it stays below the head and scrolls by itself (`VerseStudyPane`). */
  pane?: ReactNode;
}

export interface ReaderColumnsProps {
  /** Written to `data-columns`; `index.css` places everything by it. */
  columns: ReaderColumnsState;
  /** Chapter heading above the columns; it scrolls away with the text. */
  title: ReactNode;
  /** Slim sticky strip in the German column (search marks, link hint); absent = no strip. */
  strip?: ReactNode;
  /** The side columns: their heads, and their pane unless the content stands in the verse rows (`VerseSide`). */
  left?: ReaderColumn;
  right?: ReaderColumn;
  /** Laid over the columns, never part of the grid: the word detail (`WordFlyout`). */
  overlay?: ReactNode;
  /** The chapter. Direct children are placed in the German column, `.reader-text` with the verse rows spans all columns. */
  children: ReactNode;
  ref?: Ref<HTMLDivElement>;
}

function ColumnHead({ side, column }: { side: ReaderSide; column: ReaderColumn }) {
  const { t } = useTranslation();
  const right = side === "right";
  return (
    <aside
      aria-label={t(right ? "bible.sidePanel.railRight" : "bible.sidePanel.rail")}
      data-side={side}
      className="reader-head-side font-sans"
    >
      <Tabs
        idPrefix={`reader-${side}`}
        label={t(right ? "bible.sidePanel.modeGroupRight" : "bible.sidePanel.modeGroup")}
        tabs={column.tools.map((tool) => ({ key: tool, label: t(`bible.sidePanel.tab.${tool}`) }))}
        active={column.active}
        onChange={(key) => column.onChange(key as StudyTool)}
      >
        {column.children}
      </Tabs>
    </aside>
  );
}

function ColumnPane({ side, children }: { side: ReaderSide; children: ReactNode }) {
  return (
    <div data-side={side} className="reader-pane">
      <div className="reader-pane-card">{children}</div>
    </div>
  );
}

/** The light sheet behind the left column while its tool shows colour tags; its content stands in the verse rows. */
function ColumnSheet({ tool }: { tool: StudyTool }) {
  const theme = useLightTheme(tool);
  return (
    theme && <div aria-hidden="true" data-side="left" data-theme={theme} className="reader-sheet" />
  );
}

/**
 * Grid of the reader: row 1 is [left head | heading | right head], row 2 the chapter. The side heads and the strip are
 * sticky grid items that span the whole chapter, so they stay below the app header while the heading scrolls away.
 * The window stays the scroller.
 */
export function ReaderColumns({
  columns,
  title,
  strip,
  left,
  right,
  overlay,
  children,
  ref,
}: ReaderColumnsProps) {
  return (
    <div ref={ref} className="reader-columns" data-columns={columns}>
      <div className="reader-title">{title}</div>
      {left && <ColumnHead side="left" column={left} />}
      {right && <ColumnHead side="right" column={right} />}
      {strip && (
        <div ref={publishStripHeight} className="reader-strip">
          {strip}
        </div>
      )}
      <div className="reader-body">
        {left && <ColumnSheet tool={left.active} />}
        {left?.pane && <ColumnPane side="left">{left.pane}</ColumnPane>}
        {children}
        {right?.pane && <ColumnPane side="right">{right.pane}</ColumnPane>}
      </div>
      {overlay}
    </div>
  );
}
