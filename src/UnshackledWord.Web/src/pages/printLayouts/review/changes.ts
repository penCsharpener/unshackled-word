import { type PageContent, type PrintPageData, wordKeyOf } from "@/lib/printLayouts/page";

/** One difference between what is stored for a page and what is suggested. */
export type PageChange =
  | {
      kind: "start";
      /** Column 1 or 2, or the start of the next page. */
      at: number | "next";
      after?: number;
      before?: number;
      estimated: boolean;
    }
  | { kind: "lines"; after: number | null; before: number | null }
  | { kind: "break"; word: number; after?: number; before?: number };

export function changesOf(
  current: PrintPageData,
  content: PageContent,
  perPage: number,
  proposed?: PrintPageData,
): PageChange[] {
  const changes: PageChange[] = [];
  const start = (
    at: number | "next",
    stored: PrintPageData["nextPage"],
    wanted: { hebRefId: number; position: number } | undefined,
  ) => {
    const before = stored && wordKeyOf(stored);
    const after = wanted && wordKeyOf(wanted);
    const estimated = stored?.estimated ?? false;
    if (after !== undefined ? after !== before || estimated : before !== undefined && !estimated) {
      changes.push({ kind: "start", at, after, before, estimated });
    }
  };
  for (let column = 1; column <= perPage; column++) {
    start(
      column,
      current.columns.find((c) => c.column === column),
      content.columns?.find((c) => c.column === column),
    );
  }
  // a suggestion without a next page leaves it as it is
  if (content.nextPage) start("next", current.nextPage, content.nextPage);

  const lines = { after: content.lineCount ?? null, before: current.lineCount ?? null };
  if (lines.after !== lines.before) changes.push({ kind: "lines", ...lines });

  const stored = new Map(current.breaks.map((b) => [wordKeyOf(b), b.emptyLinesBefore]));
  const wanted = new Map((content.breaks ?? []).map((b) => [wordKeyOf(b), b.emptyLinesBefore]));
  for (const [word, after] of wanted) {
    if (stored.get(word) !== after) {
      changes.push({ kind: "break", word, after, before: stored.get(word) });
    }
  }
  // a paragraph that a moved page boundary hands to a neighbour stays
  const first = proposed?.columns[0];
  const from = first ? wordKeyOf(first) : 0;
  const to = proposed?.nextPage ? wordKeyOf(proposed.nextPage) : Number.POSITIVE_INFINITY;
  for (const [word, before] of stored) {
    if (!wanted.has(word) && word >= from && word < to) {
      changes.push({ kind: "break", word, before });
    }
  }
  return changes;
}
