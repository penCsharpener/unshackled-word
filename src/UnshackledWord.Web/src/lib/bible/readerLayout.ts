import type { SidePanelMode } from "./sidePanel";

/** The study tools: Verweise (TSK), Grundtext, Satzbau, LXX, Ähnlich, Orte. */
export type StudyTool = Exclude<SidePanelMode, "off">;

/** The tools with content for each verse; Orte belongs to the whole chapter. */
export type VerseTool = Exclude<StudyTool, "places">;

/** Tools that list other passages. Ähnlich shows full texts: a side column has it for the active verse only. */
export type PassageTool = "tsk" | "similar";

/** The tools of the right column. */
export type PaneTool = PassageTool | "places";

export const isPassageTool = (tool: SidePanelMode): tool is PassageTool =>
  tool === "tsk" || tool === "similar";

export const isPaneTool = (tool: SidePanelMode): tool is PaneTool =>
  tool === "places" || isPassageTool(tool);

/** In a side column these stand in its pane, not in the rows of the verses. */
export const standsInPane = (tool: SidePanelMode): tool is "similar" | "places" =>
  tool === "similar" || tool === "places";

/** The order of the tools under a verse, whatever the order they were switched on in. */
export const INLINE_TOOL_ORDER: readonly VerseTool[] = [
  "original",
  "lxx",
  "syntax",
  "tsk",
  "similar",
];

/** Where the word detail opens; `index.css` places the fly-out by this value (`data-flyout`). */
export type FlyoutPlacement = "over-left" | "over-right" | "sheet";

export interface ReaderLayout {
  /** From this viewport width on, in rem; matches a breakpoint token. */
  minWidth: string;
  /** Tabs of the left column; empty = no column. */
  left: readonly StudyTool[];
  /** Tabs of the right column. */
  right: readonly PaneTool[];
  flyout: FlyoutPlacement;
  /** The study dock stands at the bottom and opens the study sheet (phones, tablets, small windows). */
  dock: boolean;
}

const ROW_TOOLS: readonly StudyTool[] = ["original", "lxx", "syntax"];
const PANE_TOOLS: readonly PaneTool[] = ["tsk", "similar", "places"];

/** Narrowest first. No component checks a width itself: a change of the layout is a change of this table. */
export const READER_LAYOUTS: readonly [ReaderLayout, ...ReaderLayout[]] = [
  { minWidth: "0rem", left: [], right: [], flyout: "sheet", dock: true },
  {
    minWidth: "80rem",
    left: [...ROW_TOOLS, ...PANE_TOOLS],
    right: [],
    flyout: "over-left",
    dock: false,
  },
  { minWidth: "120rem", left: ROW_TOOLS, right: PANE_TOOLS, flyout: "over-right", dock: false },
];

/**
 * Side columns on screen, written to `data-columns` of `ReaderColumns`. `single`: the layout has none (study data is shown
 * under each verse); `none`: it has some, but all are hidden, so their place stays free beside the centred text.
 */
export type ReaderColumnsState = "single" | "none" | "left" | "right" | "both";

export type ReaderSide = "left" | "right";

export function readerColumns(
  layout: Pick<ReaderLayout, "left" | "right">,
  hidden: readonly ReaderSide[],
): ReaderColumnsState {
  if (layout.left.length === 0 && layout.right.length === 0) return "single";
  const left = layout.left.length > 0 && !hidden.includes("left");
  const right = layout.right.length > 0 && !hidden.includes("right");
  if (left && right) return "both";
  return left ? "left" : right ? "right" : "none";
}

export const layoutQuery = (layout: ReaderLayout) => `(min-width: ${layout.minWidth})`;

/** The widest entry that fits; the first one when nothing is known about the width (tests, SSR). */
export function pickReaderLayout(
  matches: (query: string) => boolean,
  layouts: readonly [ReaderLayout, ...ReaderLayout[]] = READER_LAYOUTS,
): ReaderLayout {
  return layouts.findLast((layout) => matches(layoutQuery(layout))) ?? layouts[0];
}
