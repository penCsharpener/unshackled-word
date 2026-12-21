import { useCallback, useState } from "react";
import type { ReaderSide, StudyTool } from "./readerLayout";
import { SIDE_PANEL_MODES } from "./sidePanel";

export const READER_LEFT_KEY = "uw.reader.left";
/** Hidden side columns, separated by spaces; empty = all are shown. */
export const READER_COLUMNS_KEY = "uw.reader.columns";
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

/** Tool of the left column and the hidden columns, for all chapters and remembered in this browser. */
export function useReaderSettings() {
  const [leftTool, setTool] = useState(readLeftTool);
  const [hiddenColumns, setHidden] = useState(readHiddenColumns);
  const setLeftTool = useCallback((tool: StudyTool) => {
    write(READER_LEFT_KEY, tool);
    setTool(tool);
  }, []);
  const setColumnHidden = useCallback((side: ReaderSide, hide: boolean) => {
    const next = withSide(readHiddenColumns(), side, hide);
    writeHiddenColumns(next);
    setHidden(next);
  }, []);
  return { leftTool, setLeftTool, hiddenColumns, setColumnHidden };
}

/** The tool a column shows: a stored one that the chapter does not have falls back to the Grundtext, the setting stays. */
export const effectiveTool = (tool: StudyTool, tools: readonly StudyTool[]): StudyTool =>
  tools.includes(tool) ? tool : "original";

/** `G` in a column: the next of its tabs, after the last one the first. */
export const nextTool = (tool: StudyTool, tools: readonly StudyTool[]): StudyTool =>
  tools[(tools.indexOf(tool) + 1) % tools.length] ?? tool;
