import { type BookGeometry, type BookPageLayout, layoutColumns } from "@/lib/bible/bookLayout";
import { measureBookText } from "@/lib/bible/bookMeasure";
import type { BibleStructureBook } from "@/lib/bible/types";
import { isLeftPage } from "@/lib/printLayouts/editionPages";
import { type EffectiveStart, type PrintPageData, wordKeyOf } from "@/lib/printLayouts/page";
import type { PrintLayout } from "@/lib/printLayouts/types";
import type { useEditorWords } from "./useEditorWords";

type Text = NonNullable<ReturnType<typeof useEditorWords>["text"]>;

export const geometryOf = (layout: PrintLayout): BookGeometry => ({
  columns: layout.columnsPerPage === 1 ? 1 : 2,
  linesPerColumn: layout.linesPerColumn,
  columnWidth: layout.columnWidthEm,
  versePerLine: layout.versePerLine,
});

export interface PageState {
  columns: readonly (EffectiveStart | undefined)[];
  next: EffectiveStart | undefined;
  breaks: ReadonlyMap<number, number>;
  lines: number;
}

/** A page answer of the API as the preview draws it. */
export function stateOfData(data: PrintPageData, layout: PrintLayout): PageState {
  const start = (s: PrintPageData["nextPage"]): EffectiveStart | undefined =>
    s && { key: wordKeyOf(s), source: s.estimated ? "estimated" : "recorded" };
  return {
    columns: Array.from({ length: layout.columnsPerPage === 1 ? 1 : 2 }, (_, i) =>
      start(data.columns.find((c) => c.column === i + 1)),
    ),
    next: start(data.nextPage),
    breaks: new Map(data.breaks.map((b) => [wordKeyOf(b), b.emptyLinesBefore])),
    lines: data.lineCount ?? layout.linesPerColumn,
  };
}

/** One page laid out as readers see it, from the given starts. */
export function buildPreview(
  text: Text,
  books: readonly BibleStructureBook[],
  layout: PrintLayout,
  geometry: BookGeometry,
  page: number,
  state: PageState,
) {
  const end = state.next ? text.indexOf(state.next.key) : text.words.length;
  const at: number[] = [];
  state.columns.forEach((start, column) => {
    const previous = at[column - 1] ?? 0;
    let index = start ? text.indexOf(start.key) : previous;
    // a computed start that a click has overtaken: share what is left
    if (column > 0 && index < previous) index = previous + Math.round((end - previous) / 2);
    at.push(index);
  });
  const from = at[0] ?? 0;
  const to = Math.max(from, end);
  const columns = at.map((start, i) => ({
    start: Math.min(start, to),
    end: Math.min(at[i + 1] ?? to, to),
    lines: state.lines,
  }));
  const titles = new Map<number, string>();
  text.words.forEach((word, index) => {
    if (text.words[index - 1]?.book !== word.book) {
      // the printed book is German, whatever the language of the interface
      titles.set(index, books.find((b) => b.id === word.book)?.nameDe ?? "");
    }
  });
  const breaks = new Map<number, number>();
  for (const [key, gap] of state.breaks) {
    const index = text.indexOf(key);
    if (index >= from && index < to) breaks.set(index, gap);
  }
  const laid = layoutColumns({
    words: text.words,
    titles,
    geometry,
    measure: measureBookText,
    breaks,
    pages: [
      {
        number: page,
        side: isLeftPage(page, layout.evenPagesLeft) ? "left" : "right",
        estimated: false,
        columns,
      },
    ],
  })[0] as BookPageLayout;
  return {
    page: laid,
    from,
    to,
    estimated: state.columns.map((start) => start?.source === "estimated"),
  };
}

/** "Epheser 1,6 – Epheser 2,3" of the words from `from` up to `to`. */
export function rangeOf(
  text: Text,
  from: number,
  to: number,
  chapterName: (book: number, chapter: number) => string,
) {
  const first = text.words[from];
  const last = text.words[to - 1];
  const name = (word: Text["words"][number]) =>
    `${chapterName(word.book ?? 0, word.chapter)},${word.verse}`;
  return first && last ? `${name(first)} – ${name(last)}` : "";
}
