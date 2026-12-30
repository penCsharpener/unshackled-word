import type { TagColor } from "@/lib/bible/colorShapes";

/** The marks of a style: every kind at most once, in any combination; without a colour there is no such mark. */
export interface ColorMarks {
  background?: TagColor;
  brackets?: TagColor;
  quotes?: TagColor;
  quotesDouble: boolean;
  underline?: TagColor;
  dottedUnderline?: TagColor;
  box?: TagColor;
  circle?: TagColor;
  marginLine?: TagColor;
  bold: boolean;
  italic: boolean;
}

export interface ColorStyle extends ColorMarks {
  id: number;
  /** The meaning, shown in the legend. */
  name: string;
  sortOrder: number;
  /** Reader tags with this style. */
  spanCount: number;
  /** Rules with this style. */
  bulkTagCount: number;
}

export interface ColorLayer {
  id: number;
  name: string;
  description?: string;
  /** The caller created the layer and may edit it. */
  mine: boolean;
  /** From the seed: nobody may edit it. */
  imported: boolean;
  /** Only for signed-in callers. */
  authorName?: string;
  hidden: boolean;
  hiddenReason?: string;
  /** Picked for the seed export; only sent to maintainers. */
  inSeed?: boolean;
  spanCount: number;
  bulkTagCount: number;
  /** In the order of the legend. */
  styles: ColorStyle[];
  /** The rules in their order; only in the answer for one layer. */
  bulkTags?: ColorRule[];
}

export type ColorWordClass = "person" | "place" | "people" | "cardinal" | "ordinal";

export const COLOR_WORD_CLASSES: readonly ColorWordClass[] = [
  "person",
  "place",
  "people",
  "cardinal",
  "ordinal",
];

/** What a rule names: word classes and Strong's keys, and the keys it never hits. */
export interface ColorRuleTargets {
  wordClasses: ColorWordClass[];
  keys: string[];
  excludedKeys: string[];
  /** Word groups whose numbers count as keys of the rule (roadmap 0045). */
  groupIds: number[];
}

/** One rule (bulk tag) of a layer. */
export interface ColorRule extends ColorRuleTargets {
  id: number;
  styleId: number;
  sortOrder: number;
  /** Source words of the whole Bible the rule hits, without the exceptions. */
  hitCount: number;
  exceptionCount: number;
}

/** One source word, addressed as in the tags. */
export interface ColorOccurrence {
  lxxRefId: number;
  position: number;
  occurrence: number;
}

export interface SaveColorRuleRequest extends ColorRuleTargets {
  styleId: number;
  sortOrder?: number;
  /** Only when creating. */
  exceptions?: ColorOccurrence[];
}

export interface ColorRulePreviewRequest extends ColorRuleTargets {
  layerId?: number;
  bulkTagId?: number;
  exceptions?: ColorOccurrence[];
  book?: number;
  page: number;
  onlyExceptions?: boolean;
}

export interface ColorHitCount {
  sourceWords: number;
  germanWords: number;
}

/** One hit with its verse in the Elb1871; `hits` are the positions of `words` the rule colours. */
export interface ColorHit extends ColorOccurrence {
  bibleBookId: number;
  chapter: number;
  verse: number;
  strongs: string;
  original: string;
  excluded: boolean;
  words: { position: number; text: string }[];
  hits: number[];
}

export interface ColorRulePreview {
  oldTestament: ColorHitCount;
  newTestament: ColorHitCount;
  keys: (ColorHitCount & { strongs: string })[];
  page: number;
  pageSize: number;
  total: number;
  occurrences: ColorHit[];
}

export interface SaveColorStyleRequest extends ColorMarks {
  name: string;
  sortOrder?: number;
}

/** What becomes of the tags and rules of a deleted style. */
export type ColorStyleTags = { moveTo: number } | { withTags: true };

/** Refusal (409) to delete a style in use. */
export interface ColorStyleUsage {
  spanCount: number;
  bulkTagCount: number;
}

/** Positions of the shown words of one verse, `from`..`to` inclusive. */
export interface ColorRange {
  verse: number;
  from: number;
  to: number;
}

/** The selected words of one verse: positions of the shown words. */
export interface ColorSpanVerse {
  verse: number;
  positions: number[];
}

export interface CreateColorSpanRequest {
  styleId: number;
  bibleBookId: number;
  chapter: number;
  level: number;
  verses: ColorSpanVerse[];
}

/**
 * One tag of a chapter: `s…` set by hand, `b…` found by a rule. A rule can be listed twice with the same id (by Strong's
 * number and by word class), so the id is no key.
 */
export interface ColorTag {
  id: string;
  styleId: number;
  byClass?: boolean;
  german: ColorRange[];
  original: ColorRange[];
  /** Single words of positions that two words share, where only some of them are tagged. */
  originalShared?: { verse: number; position: number; occurrence: number }[];
}

/** What one layer shows in one chapter. */
export interface ColorChapter {
  layerId: number;
  updatedAt: string;
  tags: ColorTag[];
}

/** One reader tag in the list of a layer. */
export interface ColorSpanItem {
  spanId: number;
  styleId: number;
  bibleBookId: number;
  chapter: number;
  /** Empty when no German word matches any more. */
  german: ColorRange[];
  text: string;
  /** A word of the tag no longer matches the text. */
  stale: boolean;
}

/** A tag or an exception of a rule with a word that no longer matches. */
export interface ColorStaleEntry {
  spanId?: number;
  bulkTagId?: number;
  bibleBookId: number;
  chapter: number;
  verse?: number;
}

export interface ColorSpanPage {
  total: number;
  page: number;
  pageSize: number;
  items: ColorSpanItem[];
  staleSpans: number;
  staleExceptions: number;
  stale: ColorStaleEntry[];
}
