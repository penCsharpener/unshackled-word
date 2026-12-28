import type { MarkKind, PlacedRun, TagRun } from "@/lib/bible/colorShapes";
import { MARK_KINDS, placeRuns } from "@/lib/bible/colorShapes";
import type { VerseWords } from "@/lib/bible/types";
import { wordKey } from "@/lib/bible/words";
import { letterClasses } from "./marks";
import { OriginalTagStore } from "./originalTags";
import type { ColorStyle, ColorTag } from "./types";

/** What the surface behind one verse draws. */
export interface VerseSurface {
  /** The runs that touch the verse, in the running word indexes of the chapter. */
  runs: readonly PlacedRun[];
  /** Running index of the first word of the verse. */
  first: number;
}

export interface ChapterTags {
  /** Its number; needed for the tags on original words. */
  chapter?: number;
  verses: readonly VerseWords[];
  tags: readonly ColorTag[];
  styles: readonly ColorStyle[];
}

/** Marks that join over the runs of neighbouring rule hits of one style. */
const JOINING: readonly MarkKind[] = ["background", "underline", "dottedUnderline"];

interface Run extends TagRun {
  styleId: number;
}

/**
 * The runs of a chapter: neighbouring shown words of one tag are one run. Every hit of a rule is a run of its own, only
 * backgrounds and underlines of the same style join.
 */
export function chapterRuns({ verses, tags, styles }: ChapterTags): {
  runs: PlacedRun[];
  letters: Map<string, string>;
} {
  const keys: string[] = [];
  const verseOfWord: number[] = [];
  const at = new Map<string, number>();
  for (const { verse, words } of verses) {
    for (const word of words) {
      if (word.position !== undefined) at.set(`${verse}:${word.position}`, keys.length);
      keys.push(wordKey(word));
      verseOfWord.push(verse);
    }
  }
  const styleOf = new Map(styles.map((style) => [style.id, style]));
  const all: Run[] = [];
  const marked = new Map<number, { bold: boolean; italic: boolean }>();
  // per kind of mark: the words a reader tag or an earlier rule has taken (04-model.md "Precedence")
  const claimed = new Map<MarkKind | "bold" | "italic", Set<number>>();
  const claimedOf = (kind: MarkKind | "bold" | "italic") => {
    let words = claimed.get(kind);
    if (!words) {
      words = new Set();
      claimed.set(kind, words);
    }
    return words;
  };
  const byRule = (tag: ColorTag) => tag.id.startsWith("b");
  // reader tags first; rules keep the order of the answer, which is their precedence
  const ordered = [...tags.entries()].sort(([, a], [, b]) => Number(byRule(a)) - Number(byRule(b)));
  for (const [order, tag] of ordered) {
    const style = styleOf.get(tag.styleId);
    if (!style) continue;
    const blocks = tag.german.map(({ verse, from, to }) => {
      const found: number[] = [];
      for (let position = from; position <= to; position++) {
        const index = at.get(`${verse}:${position}`);
        if (index !== undefined) found.push(index);
      }
      return found;
    });
    const runsOfTag = byRule(tag)
      ? // a range of a rule belongs together, but one range is no run with the next
        blocks.flatMap((block): [number, number][] =>
          block.length ? [[block[0] as number, block.at(-1) as number]] : [],
        )
      : // by hand the ranges of two verses, or two that touch, are one run
        neighbours(blocks.flat());
    const indexes = runsOfTag.map(([from, to]) =>
      Array.from({ length: to - from + 1 }, (_, i) => from + i),
    );
    for (const kind of [...MARK_KINDS, "bold", "italic"] as const) {
      const color = kind === "bold" || kind === "italic" ? undefined : style[kind];
      if (!style[kind]) continue;
      const taken = claimedOf(kind);
      for (const [at, block] of indexes.entries()) {
        const [from, to] = runsOfTag[at] as [number, number];
        // reader tags are all drawn, a rule only where the kind is still free
        const pieces = byRule(tag)
          ? neighbours(block.filter((word) => !taken.has(word)))
          : ([[from, to]] as const);
        for (const [first, last] of pieces) {
          for (let i = first; i <= last; i++) {
            taken.add(i);
            if (kind === "bold" || kind === "italic") {
              const before = marked.get(i) ?? { bold: false, italic: false };
              marked.set(i, { ...before, [kind]: true });
            }
          }
          if (kind === "bold" || kind === "italic" || !color) continue;
          const double = kind === "quotes" && style.quotesDouble;
          all.push({ kind, color, from: first, to: last, order, double, styleId: style.id });
        }
      }
    }
  }
  const letters = new Map<string, string>();
  for (const [index, marks] of marked) {
    letters.set(keys[index] as string, letterClasses({ ...marks, quotesDouble: false }));
  }
  return {
    runs: placeRuns(joinRuleRuns(all, tags), (word) => verseOfWord[word] ?? 0),
    letters,
  };
}

/** Neighbouring indexes as `[from, to]`. */
function neighbours(indexes: readonly number[]): [number, number][] {
  const spans: [number, number][] = [];
  for (const index of [...new Set(indexes)].sort((a, b) => a - b)) {
    const last = spans.at(-1);
    if (last && index === last[1] + 1) last[1] = index;
    else spans.push([index, index]);
  }
  return spans;
}

function joinRuleRuns(runs: readonly Run[], tags: readonly ColorTag[]): TagRun[] {
  const joined: Run[] = [];
  const open = new Map<string, Run>();
  for (const run of [...runs].sort((a, b) => a.from - b.from)) {
    const byRule = tags[run.order]?.id.startsWith("b");
    if (!byRule || !JOINING.includes(run.kind)) {
      joined.push(run);
      continue;
    }
    const key = `${run.kind}:${run.styleId}`;
    const before = open.get(key);
    if (before && run.from <= before.to + 1) {
      before.to = Math.max(before.to, run.to);
      before.order = Math.min(before.order, run.order);
      continue;
    }
    const copy = { ...run };
    open.set(key, copy);
    joined.push(copy);
  }
  return joined.map(({ styleId: _, ...run }) => run);
}

/**
 * The colour tags of the shown chapter, kept outside React like the `SpeakerStore`: every surface subscribes to its verse
 * and every word only to its bold and italic, so arriving or changed tags render only what they touch.
 */
export class ColorTagStore {
  /** The same tags for the panels with original words (roadmap 0044.9f). */
  readonly originals = new OriginalTagStore();
  private surfaces: ReadonlyMap<number, VerseSurface> = new Map();
  private letters: ReadonlyMap<string, string> = new Map();
  private signatures: ReadonlyMap<number, string> = new Map();
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  /** The same object as long as the verse looks the same; none without a mark on the surface. */
  surfaceOf = (verse: number): VerseSurface | undefined => this.surfaces.get(verse);
  lettersOf = (key: string): string => this.letters.get(key) ?? "";

  /** `undefined`: no layer is on. */
  set(chapter: ChapterTags | undefined): void {
    this.originals.set(chapter ? [chapter] : []);
    const { runs, letters } = chapter
      ? chapterRuns(chapter)
      : { runs: [], letters: new Map<string, string>() };
    const surfaces = new Map<number, VerseSurface>();
    const signatures = new Map<number, string>();
    let first = 0;
    for (const { verse, words } of chapter?.verses ?? []) {
      const last = first + words.length - 1;
      const own = runs.filter((run) => run.to >= first && run.from <= last);
      if (own.length > 0) {
        const signature = JSON.stringify([first, words.map(wordKey), own]);
        const before = this.surfaces.get(verse);
        const same = before && this.signatures.get(verse) === signature;
        surfaces.set(verse, same ? before : { runs: own, first });
        signatures.set(verse, signature);
      }
      first = last + 1;
    }
    this.surfaces = surfaces;
    this.signatures = signatures;
    this.letters = letters;
    for (const listener of this.listeners) listener();
  }
}

/** One chapter of a book view: its words as running indexes of the Bible book. */
export interface BookChapterTags extends ChapterTags {
  /** Index of every word of `verses`, in order; undefined for a word the book did not lay out. */
  indexes: readonly (number | undefined)[];
}

/**
 * The same for the book view (roadmap 0044.7f): the runs of the chapters on screen in the word indexes of the book, asked
 * for by the words a column holds.
 */
export class BookColorTagStore {
  /** The same tags for the panels with original words (roadmap 0044.9f). */
  readonly originals = new OriginalTagStore();
  private runs: readonly PlacedRun[] = [];
  private letters: ReadonlyMap<string, string> = new Map();
  private columns = new Map<string, { signature: string; runs: readonly PlacedRun[] }>();
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  /** The runs that touch the words `first` to `last`; the same array as long as they look the same. */
  surfaceOf = (first: number, last: number): readonly PlacedRun[] | undefined => {
    const own = this.runs.filter((run) => run.to >= first && run.from <= last);
    if (own.length === 0) return undefined;
    const key = `${first}:${last}`;
    const signature = JSON.stringify(own);
    const before = this.columns.get(key);
    if (before?.signature === signature) return before.runs;
    this.columns.set(key, { signature, runs: own });
    return own;
  };
  lettersOf = (key: string): string => this.letters.get(key) ?? "";

  /** Empty: no layer is on. */
  set(chapters: readonly BookChapterTags[]): void {
    this.originals.set(chapters);
    const runs: PlacedRun[] = [];
    const letters = new Map<string, string>();
    for (const chapter of chapters) {
      const found = chapterRuns(chapter);
      for (const run of found.runs) {
        const from = chapter.indexes[run.from];
        const to = chapter.indexes[run.to];
        if (from !== undefined && to !== undefined) runs.push({ ...run, from, to });
      }
      for (const [key, classes] of found.letters) letters.set(key, classes);
    }
    this.show(runs, letters);
  }

  /** Runs that are computed already, in the indexes the columns ask with. */
  show(runs: readonly PlacedRun[], letters: ReadonlyMap<string, string>): void {
    this.runs = runs;
    this.letters = letters;
    for (const listener of this.listeners) listener();
  }
}
