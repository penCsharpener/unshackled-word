import type { WordToken } from "@/lib/bible/types";

/** `shown`: positions in the shown verse, `base`: Elb1871 positions. */
export const hasPosition = (
  positions: { shown: ReadonlySet<number>; base: ReadonlySet<number> } | undefined,
  word: WordToken,
) =>
  positions !== undefined &&
  ((word.position !== undefined && positions.shown.has(word.position)) ||
    (word.basePosition !== undefined && positions.base.has(word.basePosition)));

/** Matches of the marked search in one chapter, per verse. */
export interface SearchMarks {
  /** Elb1871 positions */
  german: ReadonlyMap<number, ReadonlySet<number>>;
  /** positions in the shown variant of a revised verse */
  revisedGerman: ReadonlyMap<number, ReadonlySet<number>>;
  /** original word ids */
  original: ReadonlyMap<number, ReadonlySet<number>>;
}

export const NO_SEARCH_MARKS: SearchMarks = {
  german: new Map(),
  revisedGerman: new Map(),
  original: new Map(),
};

export const isSearchHit = (marks: SearchMarks, verse: number, word: WordToken): boolean =>
  (word.basePosition !== undefined && marks.german.get(verse)?.has(word.basePosition) === true) ||
  (word.revisionWordId !== undefined &&
    word.position !== undefined &&
    marks.revisedGerman.get(verse)?.has(word.position) === true);
