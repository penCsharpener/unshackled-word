import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import type { SearchMarkBarProps, SearchMarkStatus } from "@/components/SearchMarkBar";
import { ApiError } from "@/lib/api";
import { bookName, chapterPath } from "@/lib/bible/books";
import type { BibleStructureBook, ChapterRef } from "@/lib/bible/types";
import {
  isVerseSearchQuery,
  type SearchVersesChapterResponse,
  useVerseChapterMatches,
  useVerseNeighbours,
  verseChapterMatchesQuery,
} from "@/lib/bible/verseSearch";
import {
  grammarChapterMatchesQuery,
  isGrammarQuery,
  type SearchGrammarChapterResponse,
  useGrammarChapterMatches,
  useGrammarNeighbours,
} from "@/lib/search/grammarSearch";
import {
  markedSearch,
  setSearchMark,
  setSearchOpen,
  useSearchState,
} from "@/lib/search/searchState";
import { useSubmittedQuery } from "@/lib/search/useSubmittedQuery";
import { useMediaQuery } from "@/lib/useMediaQuery";
import type { SearchMarks } from "./pageMarks";

const NO_CHAPTERS: readonly number[] = [];
const dataOf = <T>(results: UseQueryResult<T>[]) => results.map((r) => r.data);

/**
 * Search marks (roadmap 0029.2f, 0029.10f): the overlay's query, while "Treffer im Text markieren" is on, marks its
 * matches in the shown chapters. The engine is the grammar search (original words by their StepGreekWords id, German
 * words by their Elb1871 position) or the verse search (German words only: by Elb1871 position, or by the position
 * in the shown variant for a revised verse). Variant words are matched through `basePosition`; a variant-only word
 * is never marked by an Elb1871 position. From lg both overlay columns are shown.
 */
export function useSearchMarks(
  books: readonly BibleStructureBook[] | undefined,
  ref: ChapterRef | null,
  level: number,
  /** further chapters on screen (the book view); status, count and arrows are those of the chapter of `ref` */
  others = NO_CHAPTERS,
) {
  const { i18n } = useTranslation();
  const navigate = useNavigate();
  const wideSearch = useMediaQuery("(min-width: 64rem)");
  const search = useSearchState();
  const { query: submitted } = useSubmittedQuery(search.query);
  const marked = ref
    ? markedSearch({ ...search, query: submitted }, isGrammarQuery, wideSearch)
    : null;
  const query = marked?.query ?? "";
  const grammarMark = marked?.engine === "grammar" ? query : "";
  const verseMark = marked?.engine === "verses" ? query : "";
  const invalid = verseMark !== "" && !isVerseSearchQuery(verseMark);
  const bookId = ref?.bookId ?? 0;
  const chapter = ref?.chapter ?? 0;
  const grammarMatches = useGrammarChapterMatches(grammarMark, bookId, chapter);
  const grammarNeighbours = useGrammarNeighbours(grammarMark, bookId, chapter);
  const verseMatches = useVerseChapterMatches(verseMark, bookId, chapter, level);
  const verseNeighbours = useVerseNeighbours(verseMark, bookId, chapter, level);
  const rest = others.filter((c) => c !== chapter);
  const grammarRest = useQueries({
    queries: (grammarMark === "" ? NO_CHAPTERS : rest).map((c) =>
      grammarChapterMatchesQuery(grammarMark, bookId, c),
    ),
    combine: dataOf<SearchGrammarChapterResponse>,
  });
  const verseRest = useQueries({
    queries: (verseMark === "" ? NO_CHAPTERS : rest).map((c) =>
      verseChapterMatchesQuery(verseMark, bookId, c, level),
    ),
    combine: dataOf<SearchVersesChapterResponse>,
  });
  const restKey = rest.join(" ");
  // biome-ignore lint/correctness/useExhaustiveDependencies: `rest` is named by `restKey`
  const byChapter = useMemo(() => {
    const map = new Map<number, SearchMarks>();
    const chapters = [chapter, ...rest];
    chapters.forEach((c, at) => {
      const german = new Map<number, ReadonlySet<number>>();
      const revisedGerman = new Map<number, ReadonlySet<number>>();
      const original = new Map<number, ReadonlySet<number>>();
      if (grammarMark !== "") {
        const data = at === 0 ? grammarMatches.data : grammarRest[at - 1];
        for (const verse of data?.verses ?? []) {
          german.set(verse.verse, new Set(verse.germanPositions));
          original.set(verse.verse, new Set(verse.originalWordIds));
        }
      } else if (verseMark !== "") {
        const data = at === 0 ? verseMatches.data : verseRest[at - 1];
        for (const verse of data?.verses ?? []) {
          (verse.revised ? revisedGerman : german).set(verse.verse, new Set(verse.positions));
        }
      }
      map.set(c, { german, revisedGerman, original });
    });
    return map;
  }, [
    grammarMark,
    verseMark,
    chapter,
    restKey,
    grammarMatches.data,
    verseMatches.data,
    grammarRest,
    verseRest,
  ]);

  const matches = verseMark !== "" ? verseMatches : grammarMatches;
  const neighbours = verseMark !== "" ? verseNeighbours : grammarNeighbours;
  const status: SearchMarkStatus = invalid
    ? "incomplete"
    : matches.isError
      ? matches.error instanceof ApiError && matches.error.status === 400
        ? "incomplete"
        : "error"
      : matches.isPending
        ? "loading"
        : (matches.data?.total ?? 0) > 0
          ? "hits"
          : "none";
  /** Previous / next chapter with a hit of the marked search, when the book is known. */
  const hit = (direction: "previous" | "next") => {
    const target = neighbours.data?.[direction];
    const book = target && books?.find((b) => b.id === target.bibleBookId);
    return target && book
      ? {
          path: chapterPath({ bookId: target.bibleBookId, chapter: target.chapter }),
          label: `${bookName(book, i18n.language)} ${target.chapter}`,
        }
      : undefined;
  };
  const previous = hit("previous");
  const next = hit("next");
  /** Props of the `SearchMarkBar`; absent while nothing is marked. */
  const bar: SearchMarkBarProps | undefined =
    query === ""
      ? undefined
      : {
          query,
          status,
          count: matches.data?.total,
          previous: previous?.label,
          next: next?.label,
          onNavigate: (direction) => {
            const target = direction === "previous" ? previous : next;
            if (target) navigate(target.path);
          },
          onOpen: () => setSearchOpen(true),
          onOff: () => setSearchMark(false),
        };
  return { byChapter, bar };
}
