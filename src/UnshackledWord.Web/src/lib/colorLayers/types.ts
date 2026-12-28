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
  spanCount: number;
  bulkTagCount: number;
  /** In the order of the legend. */
  styles: ColorStyle[];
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
