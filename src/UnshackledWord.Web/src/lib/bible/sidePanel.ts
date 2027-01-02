import { queryOptions, useQuery } from "@tanstack/react-query";
import { useCallback, useState } from "react";
import { type AuthState, useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { BASE_LEVEL, bibleApi } from "./api";
import type { ChapterRef, VerseSimilarVerses } from "./types";

export type SidePanelMode = "tsk" | "original" | "syntax" | "lxx" | "similar" | "places" | "off";

export const SIDE_PANEL_MODES: readonly SidePanelMode[] = [
  "tsk",
  "original",
  "syntax",
  "lxx",
  "similar",
  "places",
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
 * Next state of the `G` shortcut while the content is shown under each verse: TSK → Grundtext → Satzbau → Septuaginta → Ähnliche Verse → off → TSK (notes have
 * their own overlay, `N`); the LXX and Satzbau steps are skipped where they are not available, and Orte belongs to no verse.
 */
export function nextSidePanelMode(
  mode: SidePanelMode,
  lxxAvailable = true,
  syntaxAvailable = true,
): SidePanelMode {
  const modes: readonly SidePanelMode[] = sidePanelModes(lxxAvailable, syntaxAvailable).filter(
    (m) => m !== "places",
  );
  return modes[(modes.indexOf(mode) + 1) % modes.length] ?? "tsk";
}

/** "Nur hervorgehobene" in the TSK panel header (roadmap 0024.3f), remembered per browser. */
export const TSK_ONLY_HIGHLIGHTED_KEY = "uw.tsk.onlyHighlighted";

/** Stored "only highlighted" choice; off when nothing (or no storage) is there. */
function readTskOnlyHighlighted(): boolean {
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
  /**
   * Septuagint text of a chapter (roadmap 0028.4f), both Daniel forms in one entry. Admin/Maintainer have an entry of their
   * own: their answer has more fields (proposals, links from MACULA), which must not outlive the session.
   */
  lxx: (bookId: number, chapter: number, isMaintainer = false) =>
    ["bible", "chapterLxx", bookId, chapter, ...(isMaintainer ? ["maintainer"] : [])] as const,
  /** MACULA syntax of a chapter (roadmap 0033.5f). */
  syntax: (bookId: number, chapter: number) => ["bible", "chapterSyntax", bookId, chapter] as const,
  /** Places of a chapter with their locations (roadmap 0048.5f). */
  places: (bookId: number, chapter: number) => ["bible", "chapterPlaces", bookId, chapter] as const,
  /** All (up to 30) similar verses of one verse, for "Mehr anzeigen". */
  similarOfVerse: (hebRefId: number) => ["bible", "similarVersesOfVerse", hebRefId] as const,
};

/** Hits per verse in the chapter request; the verse request ("mehr") returns up to 30. */
export const SIMILAR_CHAPTER_LIMIT = 10;

/* The chapter data of the study tools, one request per chapter and tool: for one chapter (hooks below) or several. */

export const chapterCrossReferencesQuery = (
  bookId: number,
  chapter: number,
  includeHidden: boolean,
  level: number,
) =>
  queryOptions({
    queryKey: sidePanelKeys.crossReferences(bookId, chapter, includeHidden, level),
    queryFn: ({ signal }) =>
      bibleApi.chapterCrossReferences(bookId, chapter, signal, includeHidden, level),
    staleTime: Number.POSITIVE_INFINITY,
  });

export const chapterOriginalsQuery = (bookId: number, chapter: number) =>
  queryOptions({
    queryKey: sidePanelKeys.originals(bookId, chapter),
    queryFn: ({ signal }) => bibleApi.chapterOriginals(bookId, chapter, signal),
    staleTime: Number.POSITIVE_INFINITY,
  });

export const chapterSimilarQuery = (bookId: number, chapter: number) =>
  queryOptions({
    queryKey: sidePanelKeys.similar(bookId, chapter),
    queryFn: ({ signal }) => bibleApi.similarVerses(bookId, chapter, SIMILAR_CHAPTER_LIMIT, signal),
    staleTime: Number.POSITIVE_INFINITY,
  });

/** Waits for the session: before, the answer of a maintainer would be kept under the key of everyone. */
export const chapterLxxQuery = (
  bookId: number,
  chapter: number,
  { status, user }: Pick<AuthState, "status" | "user">,
) =>
  queryOptions({
    queryKey: sidePanelKeys.lxx(bookId, chapter, hasWriteRole(user)),
    queryFn: ({ signal }) => bibleApi.lxxChapter(bookId, chapter, signal),
    staleTime: Number.POSITIVE_INFINITY,
    enabled: status !== "loading",
  });

export const chapterSyntaxQuery = (bookId: number, chapter: number) =>
  queryOptions({
    queryKey: sidePanelKeys.syntax(bookId, chapter),
    queryFn: ({ signal }) => bibleApi.syntaxChapter(bookId, chapter, signal),
    staleTime: Number.POSITIVE_INFINITY,
  });

export const chapterPlacesQuery = (bookId: number, chapter: number) =>
  queryOptions({
    queryKey: sidePanelKeys.places(bookId, chapter),
    queryFn: ({ signal }) => bibleApi.chapterPlaces(bookId, chapter, signal),
    staleTime: Number.POSITIVE_INFINITY,
  });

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
    ...chapterCrossReferencesQuery(bookId, chapter, includeHidden, level),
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
    ...chapterOriginalsQuery(ref?.bookId ?? 0, ref?.chapter ?? 0),
    enabled: enabled && ref !== null,
  });
}

/**
 * Similar verses of a chapter (roadmap 0027.3f): one request for all verses, fetched only while the mode is shown.
 * Changes only with a rebuild, so it is never refetched on its own.
 */
export function useChapterSimilarVerses(ref: ChapterRef | null, enabled: boolean) {
  return useQuery({
    ...chapterSimilarQuery(ref?.bookId ?? 0, ref?.chapter ?? 0),
    enabled: enabled && ref !== null,
  });
}

/**
 * Septuagint text of an Old Testament chapter (roadmap 0028.4f): one request for all verses, fetched only while the
 * mode is shown. The text changes only with a reimport, so it is never refetched on its own.
 */
export function useLxxChapter(ref: ChapterRef | null, enabled: boolean) {
  const auth = useAuth();
  return useQuery({
    ...chapterLxxQuery(ref?.bookId ?? 0, ref?.chapter ?? 0, auth),
    enabled: enabled && ref !== null && auth.status !== "loading",
  });
}

/** First and last book with MACULA data (Elberfelder counting, Genesis to Revelation). */
export function hasSyntaxBook(bookId: number): boolean {
  return bookId >= 1 && bookId <= 66;
}

/** MACULA syntax of a chapter (roadmap 0033.5f): one request, fetched only while the mode is shown; changes only with a reimport. */
export function useChapterSyntax(ref: ChapterRef | null, enabled: boolean) {
  return useQuery({
    ...chapterSyntaxQuery(ref?.bookId ?? 0, ref?.chapter ?? 0),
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
