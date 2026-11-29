import { queryOptions, useQuery } from "@tanstack/react-query";
import { useCallback, useState } from "react";
import { BASE_LEVEL, bibleApi } from "./api";
import type { ChapterRef, VerseSimilarVerses } from "./types";

export type SidePanelMode = "tsk" | "original" | "syntax" | "lxx" | "similar" | "off";

export const SIDE_PANEL_KEY = "uw.sidePanel";
export const SIDE_PANEL_MODES: readonly SidePanelMode[] = [
  "tsk",
  "original",
  "syntax",
  "lxx",
  "similar",
  "off",
];
const MODES = SIDE_PANEL_MODES;

/**
 * Modes offered in a chapter: without the LXX (roadmap 0028.4f) in New Testament chapters, without "Satzbau"
 * (roadmap 0033.5f) where no MACULA data exists (books outside 1..66, empty tables).
 */
export function sidePanelModes(
  lxxAvailable: boolean,
  syntaxAvailable = true,
): readonly SidePanelMode[] {
  return MODES.filter(
    (mode) => (mode !== "lxx" || lxxAvailable) && (mode !== "syntax" || syntaxAvailable),
  );
}

/**
 * Next state of the `G` shortcut: TSK → Grundtext → Satzbau → Septuaginta → Ähnliche Verse → off → TSK (notes have
 * their own overlay, `N`); the LXX and Satzbau steps are skipped where they are not available.
 */
export function nextSidePanelMode(
  mode: SidePanelMode,
  lxxAvailable = true,
  syntaxAvailable = true,
): SidePanelMode {
  const modes = sidePanelModes(lxxAvailable, syntaxAvailable);
  return modes[(modes.indexOf(mode) + 1) % modes.length] ?? "tsk";
}

/**
 * The mode a chapter shows: a stored LXX choice shows the Grundtext in New Testament chapters, a stored Satzbau choice
 * shows it where there is no syntax data (the choice itself stays, so the next chapter shows it again).
 */
export function effectiveSidePanelMode(
  mode: SidePanelMode,
  lxxAvailable: boolean,
  syntaxAvailable = true,
): SidePanelMode {
  if (mode === "lxx" && !lxxAvailable) return "original";
  if (mode === "syntax" && !syntaxAvailable) return "original";
  return mode;
}

/** Stored mode; anything unknown (or no storage, or the former `notes` mode) falls back to TSK. */
export function readSidePanelMode(): SidePanelMode {
  try {
    const raw = localStorage.getItem(SIDE_PANEL_KEY);
    return MODES.find((mode) => mode === raw) ?? "tsk";
  } catch {
    return "tsk";
  }
}

/** Stores the side panel choice for the reader (also used by links that open the reader with a given mode). */
export function writeSidePanelMode(mode: SidePanelMode): void {
  try {
    localStorage.setItem(SIDE_PANEL_KEY, mode);
  } catch {
    // storage unavailable: the choice only lasts for this page view
  }
}

/** The reader's side panel choice, global for all chapters and remembered in this browser. */
export function useSidePanelMode() {
  const [mode, setMode] = useState<SidePanelMode>(readSidePanelMode);
  const update = useCallback((next: SidePanelMode) => {
    writeSidePanelMode(next);
    setMode(next);
  }, []);
  return [mode, update] as const;
}

/** "Nur hervorgehobene" in the TSK panel header (roadmap 0024.3f), remembered per browser. */
export const TSK_ONLY_HIGHLIGHTED_KEY = "uw.tsk.onlyHighlighted";

/** Stored "only highlighted" choice; off when nothing (or no storage) is there. */
export function readTskOnlyHighlighted(): boolean {
  try {
    return localStorage.getItem(TSK_ONLY_HIGHLIGHTED_KEY) === "true";
  } catch {
    return false;
  }
}

/** The reader's "only highlighted cross references" choice, global for all chapters. */
export function useTskOnlyHighlighted() {
  const [value, setValue] = useState(readTskOnlyHighlighted);
  const update = useCallback((next: boolean) => {
    try {
      localStorage.setItem(TSK_ONLY_HIGHLIGHTED_KEY, String(next));
    } catch {
      // storage unavailable: the choice only lasts for this page view
    }
    setValue(next);
  }, []);
  return [value, update] as const;
}

export const sidePanelKeys = {
  /** `includeHidden` (curators' curate mode) is a separate cache entry. */
  crossReferences: (bookId: number, chapter: number, includeHidden = false, level = BASE_LEVEL) =>
    ["bible", "chapterCrossReferences", bookId, chapter, includeHidden, level] as const,
  /** Prefix of every cached chapter of cross references, for invalidation after a curation save. */
  crossReferencesAll: ["bible", "chapterCrossReferences"] as const,
  originals: (bookId: number, chapter: number) =>
    ["bible", "chapterOriginals", bookId, chapter] as const,
  /** Prefix of every cached chapter of the originals, for invalidation after a mapping save. */
  originalsAll: ["bible", "chapterOriginals"] as const,
  /** Similar verses of a chapter (roadmap 0027.3f), `limit` hits per verse. */
  similar: (bookId: number, chapter: number, limit = SIMILAR_CHAPTER_LIMIT) =>
    ["bible", "chapterSimilarVerses", bookId, chapter, limit] as const,
  /** Septuagint text of a chapter (roadmap 0028.4f), both Daniel forms in one entry. */
  lxx: (bookId: number, chapter: number) => ["bible", "chapterLxx", bookId, chapter] as const,
  /** MACULA syntax of a chapter (roadmap 0033.5f). */
  syntax: (bookId: number, chapter: number) => ["bible", "chapterSyntax", bookId, chapter] as const,
  /** All (up to 30) similar verses of one verse, for "Mehr anzeigen". */
  similarOfVerse: (hebRefId: number) => ["bible", "similarVersesOfVerse", hebRefId] as const,
};

/** Hits per verse in the chapter request; the verse request ("mehr") returns up to 30. */
export const SIMILAR_CHAPTER_LIMIT = 10;

/**
 * TSK of a chapter: one request for all verses, changed only by a curation save (which invalidates it). With
 * `includeHidden` (curate mode, Admin/Maintainer) hidden links come back too; switching keeps the other list of the
 * same chapter on screen until the new one arrives.
 */
export function useChapterCrossReferences(
  ref: ChapterRef | null,
  enabled: boolean,
  includeHidden = false,
  level = BASE_LEVEL,
) {
  const bookId = ref?.bookId ?? 0;
  const chapter = ref?.chapter ?? 0;
  return useQuery({
    ...queryOptions({
      queryKey: sidePanelKeys.crossReferences(bookId, chapter, includeHidden, level),
      queryFn: ({ signal }) =>
        bibleApi.chapterCrossReferences(bookId, chapter, signal, includeHidden, level),
      staleTime: Number.POSITIVE_INFINITY,
    }),
    placeholderData: (previous, previousQuery) =>
      previousQuery?.queryKey[2] === bookId && previousQuery.queryKey[3] === chapter
        ? previous
        : undefined,
    enabled: enabled && ref !== null,
  });
}

/** Original words of a chapter. Links change when a mapping is saved, see `useSaveVerseMapping`. */
export function useChapterOriginals(ref: ChapterRef | null, enabled: boolean) {
  return useQuery({
    ...queryOptions({
      queryKey: sidePanelKeys.originals(ref?.bookId ?? 0, ref?.chapter ?? 0),
      queryFn: ({ signal }) =>
        bibleApi.chapterOriginals(ref?.bookId ?? 0, ref?.chapter ?? 0, signal),
      staleTime: Number.POSITIVE_INFINITY,
    }),
    enabled: enabled && ref !== null,
  });
}

/**
 * Similar verses of a chapter (roadmap 0027.3f): one request for all verses, fetched only while the mode is shown.
 * Changes only with a rebuild, so it is never refetched on its own.
 */
export function useChapterSimilarVerses(ref: ChapterRef | null, enabled: boolean) {
  return useQuery({
    ...queryOptions({
      queryKey: sidePanelKeys.similar(ref?.bookId ?? 0, ref?.chapter ?? 0),
      queryFn: ({ signal }) =>
        bibleApi.similarVerses(ref?.bookId ?? 0, ref?.chapter ?? 0, SIMILAR_CHAPTER_LIMIT, signal),
      staleTime: Number.POSITIVE_INFINITY,
    }),
    enabled: enabled && ref !== null,
  });
}

/**
 * Septuagint text of an Old Testament chapter (roadmap 0028.4f): one request for all verses, fetched only while the
 * mode is shown. The text changes only with a reimport, so it is never refetched on its own.
 */
export function useLxxChapter(ref: ChapterRef | null, enabled: boolean) {
  return useQuery({
    ...queryOptions({
      queryKey: sidePanelKeys.lxx(ref?.bookId ?? 0, ref?.chapter ?? 0),
      queryFn: ({ signal }) => bibleApi.lxxChapter(ref?.bookId ?? 0, ref?.chapter ?? 0, signal),
      staleTime: Number.POSITIVE_INFINITY,
    }),
    enabled: enabled && ref !== null,
  });
}

/** First and last book with MACULA data (Elberfelder counting, Genesis to Revelation). */
export function hasSyntaxBook(bookId: number): boolean {
  return bookId >= 1 && bookId <= 66;
}

/** MACULA syntax of a chapter (roadmap 0033.5f): one request, fetched only while the mode is shown; changes only with a reimport. */
export function useChapterSyntax(ref: ChapterRef | null, enabled: boolean) {
  return useQuery({
    ...queryOptions({
      queryKey: sidePanelKeys.syntax(ref?.bookId ?? 0, ref?.chapter ?? 0),
      queryFn: ({ signal }) => bibleApi.syntaxChapter(ref?.bookId ?? 0, ref?.chapter ?? 0, signal),
      staleTime: Number.POSITIVE_INFINITY,
    }),
    enabled: enabled && ref !== null,
  });
}

/** Up to 30 similar verses of one verse; the hits repeat the first ten, so the result replaces the list. */
export const similarVersesOfVerseQuery = (hebRefId: number) =>
  queryOptions<VerseSimilarVerses>({
    queryKey: sidePanelKeys.similarOfVerse(hebRefId),
    queryFn: ({ signal }) => bibleApi.similarVersesOfVerse(hebRefId, signal),
    staleTime: Number.POSITIVE_INFINITY,
  });
