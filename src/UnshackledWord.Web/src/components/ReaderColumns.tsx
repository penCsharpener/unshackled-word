import type { ReactNode, Ref } from "react";
import { useTranslation } from "react-i18next";
import type { ReaderColumnsState, StudyTool } from "@/lib/bible/readerLayout";
import { publishHeight } from "@/lib/publishHeight";
import { Tabs } from "./Tabs";

const publishHeadHeight = publishHeight("--reader-head-h");

export interface ReaderColumn {
  /** Tools of the column that the chapter has, in the order of the tabs. */
  tools: readonly StudyTool[];
  active: StudyTool;
  onChange: (tool: StudyTool) => void;
  /** Below the tabs: options and status of the active tool. */
  children: ReactNode;
}

export interface ReaderColumnsProps {
  /** Written to `data-columns`; `index.css` places everything by it. */
  columns: ReaderColumnsState;
  /** Head of the German column, sticky below the app header. */
  head: ReactNode;
  /** Head of the left column; its content stands in the verse rows (`VerseSide`). */
  left?: ReaderColumn;
  /** Laid over the columns, never part of the grid: the word detail (`WordFlyout`). */
  overlay?: ReactNode;
  /** The chapter. Direct children are placed in the German column, `.reader-text` with the verse rows spans all columns. */
  children: ReactNode;
  ref?: Ref<HTMLDivElement>;
}

/** Grid of the reader: the German text with optional side columns, their heads and tabs. The window stays the scroller. */
export function ReaderColumns({ columns, head, left, overlay, children, ref }: ReaderColumnsProps) {
  const { t } = useTranslation();
  return (
    <div ref={ref} className="reader-columns" data-columns={columns}>
      <div ref={publishHeadHeight} className="reader-head" data-testid="reader-sticky-head">
        <div className="reader-head-main">{head}</div>
        {left && (
          <aside aria-label={t("bible.sidePanel.rail")} className="reader-head-left font-sans">
            <Tabs
              idPrefix="reader-left"
              label={t("bible.sidePanel.modeGroup")}
              tabs={left.tools.map((tool) => ({
                key: tool,
                label: t(`bible.sidePanel.tab.${tool}`),
              }))}
              active={left.active}
              onChange={(key) => left.onChange(key as StudyTool)}
            >
              {left.children}
            </Tabs>
          </aside>
        )}
      </div>
      <div className="reader-body">{children}</div>
      {overlay}
    </div>
  );
}
