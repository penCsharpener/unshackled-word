import { act, renderHook } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import {
  effectiveTool,
  nextTool,
  OLD_SIDE_PANEL_KEY,
  openReaderWithLeftTool,
  READER_COLUMNS_KEY,
  READER_INLINE_KEY,
  READER_LEFT_KEY,
  READER_RIGHT_KEY,
  readHiddenColumns,
  readInlineTools,
  readLeftTool,
  readRightTool,
  useReaderSettings,
} from "./readerSettings";

afterEach(() => localStorage.clear());

describe("reader settings", () => {
  it("starts with the Grundtext in a shown left column", () => {
    expect(readLeftTool()).toBe("original");
    expect(readHiddenColumns()).toEqual([]);
  });

  it.each(["tsk", "original", "syntax", "lxx", "similar"])(
    "takes %s over from uw.sidePanel",
    (tool) => {
      localStorage.setItem(OLD_SIDE_PANEL_KEY, tool);
      expect(readLeftTool()).toBe(tool);
      expect(readHiddenColumns()).toEqual([]);
    },
  );

  it.each([
    ["tsk", "tsk"],
    ["similar", "similar"],
    ["original", "tsk"],
    ["off", "tsk"],
  ])("starts the right column for the old value %s with %s", (old, tool) => {
    localStorage.setItem(OLD_SIDE_PANEL_KEY, old);
    expect(readRightTool()).toBe(tool);
  });

  it("remembers the tool of the right column and ignores one it does not have", () => {
    localStorage.setItem(OLD_SIDE_PANEL_KEY, "tsk");
    const { result } = renderHook(useReaderSettings);
    act(() => result.current.setRightTool("similar"));
    expect(result.current.rightTool).toBe("similar");
    expect(localStorage.getItem(READER_RIGHT_KEY)).toBe("similar");
    expect(readRightTool()).toBe("similar");
    expect(readLeftTool()).toBe("tsk");
    localStorage.setItem(READER_RIGHT_KEY, "lxx");
    expect(readRightTool()).toBe("tsk");
  });

  it("takes a switched off side panel over as a hidden column", () => {
    localStorage.setItem(OLD_SIDE_PANEL_KEY, "off");
    expect(readLeftTool()).toBe("original");
    expect(readHiddenColumns()).toEqual(["left"]);
  });

  it.each(["bogus", "notes"])("ignores the unknown old value %s", (value) => {
    localStorage.setItem(OLD_SIDE_PANEL_KEY, value);
    expect(readLeftTool()).toBe("original");
    expect(readHiddenColumns()).toEqual([]);
  });

  it("prefers the new settings and never writes the old one", () => {
    localStorage.setItem(OLD_SIDE_PANEL_KEY, "off");
    const { result } = renderHook(useReaderSettings);
    act(() => {
      result.current.setLeftTool("syntax");
      result.current.setColumnHidden("left", false);
    });
    expect(result.current.leftTool).toBe("syntax");
    expect(result.current.hiddenColumns).toEqual([]);
    expect(readLeftTool()).toBe("syntax");
    expect(readHiddenColumns()).toEqual([]);
    expect(localStorage.getItem(OLD_SIDE_PANEL_KEY)).toBe("off");
  });

  it("stores the hidden sides", () => {
    const { result } = renderHook(useReaderSettings);
    act(() => result.current.setColumnHidden("right", true));
    act(() => result.current.setColumnHidden("left", true));
    expect(localStorage.getItem(READER_COLUMNS_KEY)).toBe("left right");
    act(() => result.current.setColumnHidden("right", false));
    expect(readHiddenColumns()).toEqual(["left"]);
  });

  it("a link with a tool also shows a hidden column", () => {
    localStorage.setItem(READER_COLUMNS_KEY, "left right");
    openReaderWithLeftTool("lxx");
    expect(localStorage.getItem(READER_LEFT_KEY)).toBe("lxx");
    expect(readHiddenColumns()).toEqual(["right"]);
  });

  it("shows the Grundtext for a tool the chapter does not have, and goes round the tabs", () => {
    const tools = ["original", "syntax", "tsk"] as const;
    expect(effectiveTool("lxx", tools)).toBe("original");
    expect(effectiveTool("syntax", tools)).toBe("syntax");
    expect(nextTool("original", tools)).toBe("syntax");
    expect(nextTool("tsk", tools)).toBe("original");
  });

  it("starts with no tool under the verses and takes a single old mode over until a choice is stored", () => {
    expect(readInlineTools()).toEqual([]);
    localStorage.setItem(OLD_SIDE_PANEL_KEY, "similar");
    expect(readInlineTools()).toEqual(["similar"]);
    localStorage.setItem(OLD_SIDE_PANEL_KEY, "off");
    expect(readInlineTools()).toEqual([]);
    localStorage.setItem(OLD_SIDE_PANEL_KEY, "tsk");
    const { result } = renderHook(useReaderSettings);
    expect(result.current.inlineTools).toEqual(["tsk"]);
    act(() => result.current.setInlineTools([]));
    expect(localStorage.getItem(READER_INLINE_KEY)).toBe("");
    expect(readInlineTools()).toEqual([]);
    expect(localStorage.getItem(OLD_SIDE_PANEL_KEY)).toBe("tsk");
  });

  it("stores several tools in the order of the rows and ignores unknown values", () => {
    const { result } = renderHook(useReaderSettings);
    act(() => result.current.setInlineTools(["similar", "tsk", "original"]));
    expect(localStorage.getItem(READER_INLINE_KEY)).toBe("original tsk similar");
    expect(result.current.inlineTools).toEqual(["original", "tsk", "similar"]);
    localStorage.setItem(READER_INLINE_KEY, "similar off bogus lxx");
    expect(readInlineTools()).toEqual(["lxx", "similar"]);
  });
});
