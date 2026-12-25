import { describe, expect, it } from "vitest";
import { changesOf } from "@/pages/printLayouts/review/changes";
import type { PrintPageData } from "./page";

const current: PrintPageData = {
  printLayoutId: 1,
  page: 2,
  columns: [
    { page: 2, column: 1, hebRefId: 1001001, position: 1, quotedWord: "a", estimated: false },
  ],
  breaks: [
    { hebRefId: 1001002, position: 1, emptyLinesBefore: 1, quotedWord: "b" },
    { hebRefId: 1001009, position: 1, emptyLinesBefore: 1, quotedWord: "c" },
  ],
  lineCount: 20,
};

describe("changes of a suggestion", () => {
  it("names removed starts, lines and paragraphs, not those a neighbouring page keeps", () => {
    const proposed: PrintPageData = {
      ...current,
      columns: [current.columns[0] as PrintPageData["columns"][number]],
      nextPage: {
        page: 3,
        column: 1,
        hebRefId: 1001008,
        position: 1,
        quotedWord: "d",
        estimated: false,
      },
    };
    expect(changesOf(current, { columns: [], breaks: [] }, 1, proposed)).toEqual([
      { kind: "start", at: 1, after: undefined, before: 1001001001, estimated: false },
      { kind: "lines", after: null, before: 20 },
      { kind: "break", word: 1001002001, before: 1 },
    ]);
  });

  it("is empty for the page as it stands", () => {
    const content = {
      columns: [{ column: 1, hebRefId: 1001001, position: 1 }],
      breaks: current.breaks,
      lineCount: 20,
    };
    expect(changesOf(current, content, 1)).toEqual([]);
  });
});
