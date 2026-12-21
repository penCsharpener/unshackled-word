import { useCallback, useState } from "react";
import {
  INLINE_TOOL_ORDER,
  isPaneTool,
  type PaneTool,
  type ReaderSide,
  type StudyTool,
} from "./readerLayout";
import { SIDE_PANEL_MODES } from "./sidePanel";

export const READER_LEFT_KEY = "uw.reader.left";
export const READER_RIGHT_KEY = "uw.reader.right";
/** Hidden side columns, separated by spaces; empty = all are shown. */
export const READER_COLUMNS_KEY = "uw.reader.columns";
/** Tools shown under each verse, separated by spaces; empty = none. */
export const READER_INLINE_KEY = "uw.reader.inline";
/** The one mode of all widths before roadmap 0039: only read, as long as there is no new setting. */
export const OLD_SIDE_PANEL_KEY = "uw.sidePanel";

const SIDES: readonly ReaderSide[] = ["left", "right"];

function read(key: string): string | null {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

function write(key: string, value: string): void {
  try {
    localStorage.setItem(key, value);
  } catch {
    // storage unavailable: the choice only lasts for this page view
  }
}

const asTool = (raw: string | null) =>
  SIDE_PANEL_MODES.find((mode): mode is StudyTool => mode !== "off" && mode === raw);

export function readLeftTool(): StudyTool {
  return asTool(read(READER_LEFT_KEY)) ?? asTool(read(OLD_SIDE_PANEL_KEY)) ?? "original";
}

export function readRightTool(): PaneTool {
  const stored = asTool(read(READER_RIGHT_KEY)) ?? asTool(read(OLD_SIDE_PANEL_KEY));
  return stored && isPaneTool(stored) ? stored : "tsk";
}

/** The stored tools in the order of the rows; without a stored choice the old single mode of `uw.sidePanel` (read once). */
export function readInlineTools(): readonly StudyTool[] {
  const raw = read(READER_INLINE_KEY);
  if (raw === null) {
    const old = asTool(read(OLD_SIDE_PANEL_KEY));
    return old ? [old] : [];
  }
  const stored = raw.split(" ");
  return INLINE_TOOL_ORDER.filter((tool) => stored.includes(tool));
}

export function readHiddenColumns(): readonly ReaderSide[] {
  const raw = read(READER_COLUMNS_KEY);
  if (raw === null) return read(OLD_SIDE_PANEL_KEY) === "off" ? ["left"] : [];
  return SIDES.filter((side) => raw.split(" ").includes(side));
}

function writeHiddenColumns(hidden: readonly ReaderSide[]): void {
  write(READER_COLUMNS_KEY, hidden.join(" "));
}

const withSide = (hidden: readonly ReaderSide[], side: ReaderSide, hide: boolean) =>
  SIDES.filter((s) => (s === side ? hide : hidden.includes(s)));

/** For links that open the reader with a tool: it is chosen in the left column, and the column is shown. */
export function openReaderWithLeftTool(tool: StudyTool): void {
  write(READER_LEFT_KEY, tool);
  writeHiddenColumns(withSide(readHiddenColumns(), "left", false));
}

/** Tool of each side column, the hidden columns and the tools under the verses, for all chapters and remembered in this browser. */
export function useReaderSettings() {
  const [leftTool, setTool] = useState(readLeftTool);
  const [rightTool, setRight] = useState(readRightTool);
  const [hiddenColumns, setHidden] = useState(readHiddenColumns);
  const [inlineTools, setInline] = useState(readInlineTools);
  const setLeftTool = useCallback((tool: StudyTool) => {
    write(READER_LEFT_KEY, tool);
    setTool(tool);
  }, []);
  const setRightTool = useCallback((tool: PaneTool) => {
    write(READER_RIGHT_KEY, tool);
    setRight(tool);
  }, []);
  const setColumnHidden = useCallback((side: ReaderSide, hide: boolean) => {
    const next = withSide(readHiddenColumns(), side, hide);
    writeHiddenColumns(next);
    setHidden(next);
  }, []);
  /** Replaces the set of tools under the verses; stored in the order of the rows. */
  const setInlineTools = useCallback((tools: readonly StudyTool[]) => {
    const next = INLINE_TOOL_ORDER.filter((tool) => tools.includes(tool));
    write(READER_INLINE_KEY, next.join(" "));
    setInline(next);
  }, []);
  return {
    leftTool,
    setLeftTool,
    rightTool,
    setRightTool,
    hiddenColumns,
    setColumnHidden,
    inlineTools,
    setInlineTools,
  };
}

/** The tool a column shows: a stored one that the chapter does not have falls back to the Grundtext, the setting stays. */
export const effectiveTool = (tool: StudyTool, tools: readonly StudyTool[]): StudyTool =>
  tools.includes(tool) ? tool : "original";

/** `G` in a column: the next of its tabs, after the last one the first. */
export const nextTool = (tool: StudyTool, tools: readonly StudyTool[]): StudyTool =>
  tools[(tools.indexOf(tool) + 1) % tools.length] ?? tool;
