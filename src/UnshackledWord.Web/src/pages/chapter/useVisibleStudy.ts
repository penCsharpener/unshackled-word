import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import { useLayoutEffect, useMemo } from "react";
import { useAuth } from "@/lib/auth/AuthContext";
import { type LxxForm, lxxWordsOfHebrew } from "@/lib/bible/lxx";
import type { StudyTool } from "@/lib/bible/readerLayout";
import {
  chapterCrossReferencesQuery,
  chapterLxxQuery,
  chapterOriginalsQuery,
  chapterSimilarQuery,
  chapterSyntaxQuery,
} from "@/lib/bible/sidePanel";
import { buildSyntaxIndex, type SyntaxHoverStore } from "@/lib/bible/syntaxHover";
import type {
  ChapterOriginalVerse,
  CrossReference,
  GetChapterOriginalsResponse,
  LxxElbVerse,
  SyntaxVerseData,
  VerseSimilarVerses,
} from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import { bookVerseKey } from "./bookReading";
import { linkedPositions, toolStatus, type WordPositions } from "./useChapterSidePanel";

/** A verse of which words are on the visible pages or column; `key` is its `bookVerseKey`. */
export interface VisibleVerse {
  key: number;
  chapter: number;
  verse: number;
}

/** The study data of one chapter, by verse number. */
export interface ChapterStudy {
  references: ReadonlyMap<number, CrossReference[]>;
  originals: ReadonlyMap<number, ChapterOriginalVerse>;
  language: "greek" | "hebrew";
  lexicon?: GetChapterOriginalsResponse["lexicon"];
  similar: ReadonlyMap<number, VerseSimilarVerses>;
  lxx: ReadonlyMap<number, LxxElbVerse>;
  syntax: ReadonlyMap<number, SyntaxVerseData>;
  /** tools whose data has arrived */
  ready: ReadonlySet<StudyTool>;
}

/** Only what the panels need, so that the result keeps its identity while nothing of it changes. */
const results = <T>(all: UseQueryResult<T>[]) =>
  all.map((r) => ({
    data: r.data,
    isError: r.isError,
    isPending: r.isPending,
    refetch: r.refetch,
  }));

const byVerse = <T extends { verse: number }>(verses: readonly T[] | undefined) =>
  new Map(verses?.map((v) => [v.verse, v]));

export interface VisibleStudyOptions {
  bookId: number;
  /** The chapters on screen. */
  chapters: readonly number[];
  level: number;
  /** Tools of the panels and of the study sheet. */
  tools: readonly StudyTool[];
  /** A panel shows the Grundtext: hovering a German word marks its original words. */
  showOriginal: boolean;
  /** Curate mode: hidden cross references come too. */
  tskCurate: boolean;
  onlyHighlighted: boolean;
  /** Daniel: the shown text form of the Septuagint. */
  lxxForm: LxxForm;
  words: WordSelectionStore;
  syntaxStore: SyntaxHoverStore;
}

/**
 * The chapter data of the study tools for the chapters on screen (book view, roadmap 0040), with what spans them: the
 * links between German and original words, the syntax index and the words that carry TSK links.
 */
export function useVisibleStudy({
  bookId,
  chapters,
  level,
  tools,
  showOriginal,
  tskCurate,
  onlyHighlighted,
  lxxForm,
  words,
  syntaxStore,
}: VisibleStudyOptions) {
  const auth = useAuth();
  const wantsTsk = tools.includes("tsk");
  const wantsSimilar = tools.includes("similar");
  const wantsLxx = tools.includes("lxx");
  const wantsSyntax = tools.includes("syntax");
  const needsOriginals = tools.includes("original") || wantsLxx || wantsSyntax;
  const references = useQueries({
    queries: wantsTsk
      ? chapters.map((c) => chapterCrossReferencesQuery(bookId, c, tskCurate, level))
      : [],
    combine: results,
  });
  const originals = useQueries({
    queries: needsOriginals ? chapters.map((c) => chapterOriginalsQuery(bookId, c)) : [],
    combine: results,
  });
  const similar = useQueries({
    queries: wantsSimilar ? chapters.map((c) => chapterSimilarQuery(bookId, c)) : [],
    combine: results,
  });
  const lxx = useQueries({
    queries: wantsLxx ? chapters.map((c) => chapterLxxQuery(bookId, c, auth)) : [],
    combine: results,
  });
  const syntax = useQueries({
    queries: wantsSyntax ? chapters.map((c) => chapterSyntaxQuery(bookId, c)) : [],
    combine: results,
  });

  const studies = useMemo(
    () =>
      new Map(
        chapters.map((chapter, at) => {
          const tsk = references[at]?.data;
          const original = originals[at]?.data;
          const same = similar[at]?.data;
          const septuagint = lxx[at]?.data;
          const macula = syntax[at]?.data;
          const ready = new Set<StudyTool>();
          if (tsk) ready.add("tsk");
          if (original) ready.add("original");
          if (same) ready.add("similar");
          if (septuagint) ready.add("lxx");
          if (original && macula) ready.add("syntax");
          const study: ChapterStudy = {
            references: new Map(tsk?.verses.map((v) => [v.verse, v.references])),
            originals: byVerse(original?.verses),
            language: original?.language ?? "greek",
            lexicon: original?.lexicon,
            similar: byVerse(same?.verses),
            lxx: byVerse(septuagint?.verses),
            syntax: byVerse(macula?.verses),
            ready,
          };
          return [chapter, study] as const;
        }),
      ),
    [chapters, references, originals, similar, lxx, syntax],
  );

  // the word store knows verses by their number only: the same number of two chapters is merged (word ids are unique)
  const links = useMemo(() => {
    const merged = new Map<number, ChapterOriginalVerse>();
    for (const { data } of originals) {
      for (const verse of data?.verses ?? []) {
        const same = merged.get(verse.verse);
        merged.set(
          verse.verse,
          same
            ? {
                ...same,
                words: [...same.words, ...verse.words],
                links: [...same.links, ...verse.links],
              }
            : verse,
        );
      }
    }
    return merged.size > 0 ? [...merged.values()] : undefined;
  }, [originals]);
  useLayoutEffect(() => words.setLinks(links, showOriginal), [words, links, showOriginal]);

  /** Hebrew word -> its Septuagint words; undefined without links from MACULA. */
  const lxxLinks = useMemo(
    () =>
      lxxWordsOfHebrew(
        lxx.flatMap((r) => r.data?.verses ?? []),
        lxxForm,
      ),
    [lxx, lxxForm],
  );
  useLayoutEffect(() => words.setLxxLinks(lxxLinks), [words, lxxLinks]);

  const syntaxIndex = useMemo(() => {
    const first = syntax.find((r) => r.data)?.data;
    return buildSyntaxIndex(
      first && { ...first, verses: syntax.flatMap((r) => r.data?.verses ?? []) },
      links && ({ verses: links } as GetChapterOriginalsResponse),
    );
  }, [syntax, links]);
  useLayoutEffect(() => syntaxStore.setIndex(syntaxIndex), [syntaxStore, syntaxIndex]);

  /** Words with TSK word links, by `bookVerseKey`. */
  const linkedWords = useMemo(() => {
    const map = new Map<number, WordPositions>();
    for (const [chapter, study] of studies) {
      for (const [verse, of] of study.references) {
        const positions = linkedPositions(of);
        if (positions) map.set(bookVerseKey(chapter, verse), positions);
      }
    }
    return map;
  }, [studies]);

  const queriesOf = (tool: StudyTool) =>
    tool === "syntax"
      ? [...syntax, ...originals]
      : { tsk: references, original: originals, similar, lxx, places: [] }[tool];
  const statusOf = (tool: StudyTool) => toolStatus(tool, queriesOf(tool), onlyHighlighted);
  const retry = (tool: StudyTool) => {
    for (const query of queriesOf(tool)) if (query.isError) void query.refetch();
  };

  return {
    studies,
    linkedWords,
    lxxHasMacula: lxxLinks !== undefined,
    /** The Septuagint is shown with only our few confirmed links (readers do not get those of MACULA yet). */
    fewLxxLinks: lxxLinks === undefined && lxx.some((r) => r.data?.verses.length),
    statusOf,
    retry,
  };
}
