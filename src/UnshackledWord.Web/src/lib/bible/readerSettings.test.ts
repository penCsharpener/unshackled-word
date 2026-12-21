import { act, renderHook } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import {
  effectiveTool,
  nextTool,
  OLD_SIDE_PANEL_KEY,
  openReaderWithLeftTool,
  READER_COLUMNS_KEY,
  READER_LEFT_KEY,
  readHiddenColumns,
  readLeftTool,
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
});
