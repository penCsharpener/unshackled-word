import type { TFunction } from "i18next";
import { ApiError, isRateLimited, rateLimitMessage } from "@/lib/api";
import { wordKeyOf } from "@/lib/printLayouts/page";
import type { PrintLayoutProblem } from "@/lib/printLayouts/types";

/** Where an error of the page stands. */
export type PageErrorField = "page" | "tools" | "lines" | "breaks" | "form";

export interface PageFailure {
  field: PageErrorField;
  message: string;
  /** `tools`: the button the message is about. */
  tool?: 0 | 1 | "next";
  /** The word at fault. */
  word?: number;
}

const FIELDS: Record<string, PageErrorField> = {
  pageOutOfRange: "page",
  column: "tools",
  unknownWord: "tools",
  columnOrder: "tools",
  firstColumn: "tools",
  lineCount: "lines",
  emptyLines: "breaks",
  breakDuplicate: "breaks",
  breakOutsidePage: "breaks",
};

/** Everything a sentence about a refused page can name. */
export interface PageErrorContext {
  page: number;
  firstPage: number;
  lastPage: number;
  columns: number;
  lines: number;
  /** Words that are about to be saved as paragraphs. */
  breaks: readonly number[];
  /** Name of a word, e.g. "„Gott“ (1. Mose 1,1)". */
  wordName: (key: number) => string;
  columnName: (column: number) => string;
}

export function pageFailure(
  t: TFunction,
  error: unknown,
  problem: PrintLayoutProblem | undefined,
  context: PageErrorContext,
  fallback: string,
): PageFailure {
  const form = (message: string): PageFailure => ({ field: "form", message });
  if (isRateLimited(error)) return form(rateLimitMessage(error));
  if (error instanceof ApiError && error.status === 401) {
    return form(t("printLayouts.errors.signedOut"));
  }
  if (!problem) {
    return form(
      error instanceof ApiError && error.status === 403
        ? t("printPage.errors.notAllowed")
        : t(fallback),
    );
  }
  const word =
    problem.hebRefId !== undefined && problem.position !== undefined
      ? wordKeyOf({ hebRefId: problem.hebRefId, position: problem.position })
      : undefined;
  let field = FIELDS[problem.code] ?? "form";
  // a paragraph on a word that does not exist belongs to the paragraphs
  if (problem.code === "unknownWord" && word !== undefined && context.breaks.includes(word)) {
    field = "breaks";
  }
  let tool: PageFailure["tool"];
  if (problem.code === "firstColumn") tool = 0;
  else if (problem.code === "columnOrder" && problem.page !== undefined) {
    tool = problem.page > context.page ? "next" : (problem.column ?? 1) - 1 === 1 ? 1 : 0;
  }
  const message = t(`printPage.errors.${problem.code}`, {
    first: context.firstPage,
    last: context.lastPage,
    columns: context.columns,
    lines: context.lines,
    page: problem.page,
    column: problem.column === undefined ? "" : context.columnName(problem.column),
    otherPage: problem.otherPage,
    otherColumn: problem.otherColumn === undefined ? "" : context.columnName(problem.otherColumn),
    word: word === undefined ? "" : context.wordName(word),
    context: problem.code === "columnOrder" && problem.otherPage === undefined ? "end" : undefined,
    defaultValue: t(fallback),
  });
  return { field, message, tool, word };
}
