import type { SidePanelMode } from "./sidePanel";

/** The tools with verse data: Verweise (TSK), Grundtext, Satzbau, LXX, Ähnlich. */
export type StudyTool = Exclude<SidePanelMode, "off">;

/** Where the word detail opens; `index.css` places the fly-out by this value (`data-flyout`). */
export type FlyoutPlacement = "over-left" | "over-right" | "margin-right" | "sheet";

export interface ReaderLayout {
  /** From this viewport width on, in rem; matches a breakpoint token. */
  minWidth: string;
  /** Tabs of the left column; empty = no column. */
  left: readonly StudyTool[];
  right: readonly StudyTool[];
  flyout: FlyoutPlacement;
}

/** Narrowest first. No component checks a width itself: a change of the layout is a change of this table. */
export const READER_LAYOUTS: readonly [ReaderLayout, ...ReaderLayout[]] = [
  { minWidth: "0rem", left: [], right: [], flyout: "sheet" },
  { minWidth: "64rem", left: [], right: [], flyout: "margin-right" },
];

export const layoutQuery = (layout: ReaderLayout) => `(min-width: ${layout.minWidth})`;

/** The widest entry that fits; the first one when nothing is known about the width (tests, SSR). */
export function pickReaderLayout(
  matches: (query: string) => boolean,
  layouts: readonly [ReaderLayout, ...ReaderLayout[]] = READER_LAYOUTS,
): ReaderLayout {
  return layouts.findLast((layout) => matches(layoutQuery(layout))) ?? layouts[0];
}
