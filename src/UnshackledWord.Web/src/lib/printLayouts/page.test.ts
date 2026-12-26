import { describe, expect, it } from "vitest";
import {
  draftFrom,
  firstTool,
  isDirty,
  type PageStart,
  type PrintPageData,
  rebaseDraft,
  toolAfter,
  toPageRequest,
} from "./page";

const start = (page: number, column: number, verse: number, estimated = false): PageStart => ({
  page,
  column,
  hebRefId: 1_001_000 + verse,
  position: 1,
  quotedWord: "w",
  estimated,
});
const key = (verse: number, position = 1) => (1_001_000 + verse) * 1000 + position;
const br = (verse: number, emptyLinesBefore = 1) => ({
  hebRefId: 1_001_000 + verse,
  position: 1,
  emptyLinesBefore,
  quotedWord: "w",
});
const data: PrintPageData = {
  printLayoutId: 1,
  page: 4,
  updatedAt: "a",
  columns: [start(4, 1, 10), start(4, 2, 20, true)],
  nextPage: start(5, 1, 30, true),
  breaks: [br(12), br(25, 2)],
};

describe("page draft", () => {
  it("takes recorded values only, and is clean as loaded", () => {
    const draft = draftFrom(data, 2);
    expect(draft.columns).toEqual([key(10), null]);
    expect(isDirty(data, draft)).toBe(false);
    expect(firstTool(data, draft, true)).toBe(1);
  });

  it("moves through the tools", () => {
    expect([toolAfter(0, 2, true), toolAfter(1, 2, true), toolAfter("next", 2, true)]).toEqual([
      1,
      "next",
      "break",
    ]);
    expect(toolAfter(0, 1, true)).toBe("next");
    expect(toolAfter(1, 2, false)).toBe(1);
  });

  it("leaves untouched paragraphs beyond a new page boundary to their page", () => {
    const draft = { ...draftFrom(data, 2), next: key(22) };
    expect(toPageRequest(data, draft).breaks).toEqual([
      { hebRefId: 1_001_012, position: 1, emptyLinesBefore: 1 },
    ]);
    // one the user set there is sent, so that the server can refuse it
    const added = { ...draft, breaks: new Map([...draft.breaks, [key(28), 0]]) };
    expect(toPageRequest(data, added).breaks).toHaveLength(2);
  });

  it("sends a line count that is no number as one that the server refuses", () => {
    expect(toPageRequest(data, { ...draftFrom(data, 2), lineCount: "x" }).lineCount).toBe(0);
    expect(toPageRequest(data, draftFrom(data, 2)).lineCount).toBeNull();
  });

  it("puts only the own changes on a page that changed", () => {
    const draft = draftFrom(data, 2);
    const mine = { ...draft, columns: [key(11), null], breaks: new Map([[key(25), 2]]) };
    const current: PrintPageData = {
      ...data,
      updatedAt: "b",
      lineCount: 40,
      columns: [start(4, 1, 10), start(4, 2, 21)],
      breaks: [br(12), br(25, 2), br(26)],
    };
    const merged = rebaseDraft(data, current, mine);
    expect(merged.columns).toEqual([key(11), key(21)]);
    expect(merged.lineCount).toBe("40");
    expect([...merged.breaks.keys()].sort()).toEqual([key(25), key(26)]);
  });
});
