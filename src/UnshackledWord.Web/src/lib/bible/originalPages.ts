/**
 * The original text on the pages of the book view (roadmap 0042). The German pages are laid out first; the words of each
 * of their columns are translated into original words, and only these are broken into lines. Pure: no React, no DOM.
 */
import {
  type BookColumn,
  type BookGeometry,
  type BookLine,
  type BookLineItem,
  type BookPageLayout,
  type BookScript,
  type BookWord,
  breakLines,
  type MeasureText,
  measurer,
  type OriginalVerseRef,
  titleLines,
  usedLines,
  verseLines,
} from "./bookLayout";
import type { OriginalText, OriginalTextVerse } from "./types";
import { separatorAfter } from "./words";

export const ORIGINAL_SCRIPTS = {
  greek: { lang: "grc", size: 1, lineHeight: 1.25 },
  hebrew: { lang: "he", size: 1.2, lineHeight: 1.5 },
} as const satisfies Record<OriginalText["language"], BookScript>;

/** Sizes tried for a page with a column that does not fit, relative to the script; below the last one it gets higher. */
export const ORIGINAL_SCALES = [1, 0.97, 0.94, 0.91, 0.88, 0.85] as const;

/** Stands for a verse without original text. */
export const NO_TEXT = "–";

/**
 * Before which original word a verse is cut whose first `at` German words stand before the border: where the fewest links
 * are separated, among equals nearest to the German share of the verse; without links at that share. Never before `min`
 * (an earlier cut of the same verse) and never after a maqaf.
 */
export function cutOriginal(
  verse: Pick<OriginalTextVerse, "words" | "links">,
  german: readonly Pick<BookWord, "position">[],
  at: number,
  min = 0,
): number {
  const { words, links } = verse;
  const count = words.length;
  const allowed = (cut: number) =>
    cut <= min || cut >= count || separatorAfter(words[cut - 1] ?? "") !== "";
  const share = german.length > 0 ? (at / german.length) * count : 0;

  /** Per original word: its links to German words before the border and after it. */
  const before = new Array<number>(count).fill(0);
  const after = new Array<number>(count).fill(0);
  let usable = false;
  if (links?.length) {
    const places = new Map<number, number[]>();
    german.forEach(({ position }, index) => {
      if (position === undefined) return;
      const list = places.get(position);
      if (list) list.push(index);
      else places.set(position, [index]);
    });
    for (const [position, word] of links) {
      if (word < 0 || word >= count) continue;
      for (const index of places.get(position) ?? []) {
        const side = index < at ? before : after;
        side[word] = (side[word] ?? 0) + 1;
        usable = true;
      }
    }
  }
  if (!usable) {
    let cut = Math.min(count, Math.round(share));
    while (!allowed(cut)) cut--;
    return Math.max(min, cut);
  }

  let separated = before.reduce((sum, n) => sum + n, 0);
  let best = { cut: min, separated: Number.POSITIVE_INFINITY, distance: 0 };
  for (let cut = 0; cut <= count; cut++) {
    if (cut > 0) separated += (after[cut - 1] ?? 0) - (before[cut - 1] ?? 0);
    if (cut < min || !allowed(cut)) continue;
    const distance = Math.abs(cut - share);
    if (
      separated < best.separated ||
      (separated === best.separated && distance < best.distance - 1e-9)
    ) {
      best = { cut, separated, distance };
    }
  }
  return best.cut;
}

interface OriginalWord extends BookWord {
  ref: OriginalVerseRef;
  script: BookScript;
  /** What the item of the word carries besides its text. */
  item: Pick<BookLineItem, "id" | "partial" | "addition">;
}

/** A German verse and where its original words begin in the stream. */
interface StreamVerse {
  start: number;
  end: number;
  from: number;
  /** Where its own words begin and end: additions of the LXX stand around them. */
  own: number;
  ownEnd: number;
  verse?: OriginalTextVerse;
}

/** All original words in the order of the German verses. A verse without any has the dash as its only word. */
function streamOf({ words, texts, labelOf }: OriginalLayoutInput) {
  const stream: OriginalWord[] = [];
  const verses: StreamVerse[] = [];
  const add = (
    text: string,
    word: Pick<BookWord, "chapter" | "book">,
    ref: OriginalVerseRef,
    item: OriginalWord["item"] = {},
  ) => {
    const language = texts.get(word.book ?? 0)?.language ?? "greek";
    stream.push({
      chapter: word.chapter,
      verse: ref.verse,
      text,
      book: word.book,
      ref,
      script: ORIGINAL_SCRIPTS[language],
      item,
    });
  };
  /** The words of a verse with its additions; where its own ones begin and end. */
  const addVerse = (
    verse: OriginalTextVerse | undefined,
    word: Pick<BookWord, "chapter" | "book">,
    ref: OriginalVerseRef,
  ) => {
    const additions = (before: boolean) => {
      for (const { label, ids, words, ...addition } of verse?.additions ?? []) {
        if (!!addition.before !== before) continue;
        add(labelOf?.(label, word.book ?? 0) ?? label, word, ref, { addition: "label" });
        words.forEach((text, i) => {
          add(text, word, ref, { id: ids[i], addition: "word" });
        });
      }
    };
    additions(true);
    const own = stream.length;
    if (ref.missing) add(NO_TEXT, word, ref);
    const partial = new Set(verse?.partial);
    verse?.words.forEach((text, i) => {
      add(text, word, ref, { id: verse.ids[i], ...(partial.has(i) && { partial: true }) });
    });
    const ownEnd = stream.length;
    additions(false);
    return { own, ownEnd };
  };
  let source: readonly OriginalTextVerse[] = [];
  let next = 0;
  let book: number | undefined;
  const lxx = () => texts.get(book ?? 0)?.text === "lxx" && { lxx: true as const };
  /** Verses that a revision left without a German word stand after the one before them. */
  const orphans = (before: number, at: number) => {
    for (; (source[next]?.hebRefId ?? before) < before; next++) {
      const verse = source[next] as OriginalTextVerse;
      const { hebRefId } = verse;
      const ref = { verse: hebRefId % 1000, start: at, end: at, ...lxx() };
      addVerse(verse, { chapter: Math.floor(hebRefId / 1000) % 1000, book }, ref);
    }
  };
  for (let start = 0; start < words.length; ) {
    const word = words[start] as BookWord;
    let end = start + 1;
    while (end < words.length && words[end]?.hebRefId === word.hebRefId) end++;
    if (word.book !== book) {
      orphans(Number.POSITIVE_INFINITY, start);
      book = word.book;
      source = texts.get(book ?? 0)?.verses ?? [];
      next = 0;
    }
    const id = word.hebRefId ?? 0;
    orphans(id, start);
    const verse = source[next]?.hebRefId === id ? source[next++] : undefined;
    const missing = !verse?.words.length;
    const ref = { verse: word.verse, start, end, ...(missing && { missing }), ...lxx() };
    const from = stream.length;
    verses.push({ start, end, from, ...addVerse(verse, word, ref), ...(!missing && { verse }) });
    start = end;
  }
  orphans(Number.POSITIVE_INFINITY, words.length);
  return { stream, verses };
}

export interface OriginalLayoutInput {
  /** The German pages and the words they were laid out from. */
  pages: readonly BookPageLayout[];
  words: readonly BookWord[];
  /** Original text of every Bible book among the words. */
  texts: ReadonlyMap<number, OriginalText>;
  geometry: BookGeometry;
  /** Per script: the fonts differ. */
  measureOf: (lang: BookScript["lang"]) => MeasureText;
  /** By German word index, as for the German layout. */
  titles: ReadonlyMap<number, string>;
  breaks?: ReadonlyMap<number, number>;
  /** The reference before an addition of the LXX as it is printed; default: as in the source. */
  labelOf?: (label: string, book: number) => string;
}

/** The same pages with the original text: `start` and `end` of the columns stay German word indexes. */
export function layoutOriginal(input: OriginalLayoutInput): BookPageLayout[] {
  const { pages, words, geometry, measureOf } = input;
  const { stream, verses } = streamOf(input);

  // German word index → original word index, for every place where a column or a paragraph begins
  const places = new Set([...input.titles.keys(), ...(input.breaks?.keys() ?? [])]);
  for (const page of pages) {
    for (const column of page.columns) places.add(column.start).add(column.end);
  }
  const cuts = new Map<number, number>();
  let at = 0;
  let min = 0;
  for (const place of [...places].sort((a, b) => a - b)) {
    while (at < verses.length && (verses[at] as StreamVerse).end <= place) {
      at++;
      min = 0;
    }
    const verse = verses[at];
    if (place <= 0) cuts.set(place, 0);
    else if (!verse) cuts.set(place, stream.length);
    else if (place <= verse.start) cuts.set(place, verse.from);
    // what follows the verse belongs to the column in which it ends
    else if (!verse.verse) cuts.set(place, verse.ownEnd);
    else {
      const german = words.slice(verse.start, verse.end);
      min = cutOriginal(verse.verse, german, place - verse.start, min);
      cuts.set(place, verse.own + min);
    }
  }
  const cutAt = (place: number) => cuts.get(place) ?? 0;

  const titles = new Map([...input.titles].map(([place, title]) => [cutAt(place), title]));
  const breaks = new Map<number, number>();
  for (const [place, lines] of input.breaks ?? []) {
    const cut = cutAt(place);
    breaks.set(cut, Math.max(lines, breaks.get(cut) ?? 0));
  }

  const ownLines = verseLines(geometry);
  const widths = new Map<string, ReturnType<typeof measurer>>();
  const widthIn = (lang: BookScript["lang"]) => {
    let widthOf = widths.get(lang);
    if (!widthOf) {
      widthOf = measurer(measureOf(lang));
      widths.set(lang, widthOf);
    }
    return widthOf;
  };

  /** The original words `from` to `to`; where the Testaments meet, each part in its script. */
  const breakColumn = (
    from: number,
    to: number,
    scale: number,
    star: boolean,
    wideTitle?: number,
  ) => {
    const lines: BookLine[] = [];
    let open = star;
    for (let start = from; start < to; ) {
      const { script } = stream[start] as OriginalWord;
      let end = start + 1;
      while (end < to && stream[end]?.script === script) end++;
      const part = breakLines({
        words: stream,
        from: start,
        to: end,
        titles,
        geometry,
        ownLines,
        measure: measureOf(script.lang),
        widthOf: widthIn(script.lang),
        tracking: 0,
        breaks,
        star: open,
        wideTitle,
        script: scale === 1 ? script : { ...script, size: script.size * scale },
      });
      lines.push(...part.lines);
      open = part.star;
      start = end;
    }
    return { lines, star: open };
  };

  /** The asterisk after the last page still has to be set. */
  let star = false;
  return pages.map((page) => {
    // where the German page is higher already, the original may use that height
    const capacity = Math.max(
      geometry.linesPerColumn,
      ...page.columns.map((column) => usedLines(column.lines)),
    );
    const wide = page.columns[0]?.lines.some((line) => line.kind === "title" && line.wide);
    let columns: BookColumn[] = [];
    let open = star;
    // a column that does not fit makes all of its page smaller, so that a page looks even
    for (const scale of ORIGINAL_SCALES) {
      open = star;
      let beside = 0;
      columns = page.columns.map(({ start, end }, index): BookColumn => {
        const from = cutAt(start);
        const to = Math.max(from, cutAt(end));
        const laid = breakColumn(from, to, scale, open, wide && index === 0 ? from : undefined);
        open = laid.star;
        if (beside > 0 && to > from) laid.lines.unshift({ kind: "space", height: beside });
        const over = usedLines(laid.lines) - capacity;
        const column: BookColumn = { lines: laid.lines, start, end };
        if (over > 1e-9) column.overflow = over;
        if (index === 0 && wide) beside = titleLines(column);
        return column;
      });
      if (columns.every((column) => column.overflow === undefined)) break;
    }
    star = open;
    for (const line of columns.flatMap((column) => column.lines)) {
      if (line.kind !== "text") continue;
      for (const item of line.items) {
        const word = item.word === null ? undefined : stream[item.word];
        if (word) Object.assign(item, { verse: word.ref }, word.item);
      }
    }
    return { ...page, columns };
  });
}
