import { type UseQueryResult, useQueries } from "@tanstack/react-query";
import { useLayoutEffect, useMemo } from "react";
import { useTranslation } from "react-i18next";
import type { SpeakerSetting } from "@/lib/bible/speakerSetting";
import {
  mergeLegendEntries,
  type SpeakerStore,
  speakerChapterQuery,
  speakerLegendEntries,
} from "@/lib/bible/speakers";
import type { GetSpeakerChapterResponse, VerseWords } from "@/lib/bible/types";
import type { ChapterStudy } from "./useVisibleStudy";

const combine = (results: UseQueryResult<GetSpeakerChapterResponse>[]) => ({
  data: results.map((r) => r.data),
  isError: results.some((r) => r.isError),
  retry: () => {
    for (const r of results) if (r.isError) void r.refetch();
  },
});

export interface BookSpeakersOptions {
  /** The words subscribe to it. */
  store: SpeakerStore;
  bookId: number;
  level: number;
  setting: SpeakerSetting;
  /** The chapters on screen. */
  chapters: readonly number[];
  versesOf: ReadonlyMap<number, VerseWords[]>;
  studies: ReadonlyMap<number, ChapterStudy>;
}

/**
 * Speakers of the chapters on screen (book view, roadmap 0041.5f): asked for only while the colours are on, kept when they
 * are switched off so that switching renders no word. Each chapter has its own colours, the legend is one.
 */
export function useBookSpeakers({
  store,
  bookId,
  level,
  setting,
  chapters,
  versesOf,
  studies,
}: BookSpeakersOptions) {
  const { i18n } = useTranslation();
  const { data, isError, retry } = useQueries({
    queries: chapters.map((chapter) => ({
      ...speakerChapterQuery(bookId, chapter, level),
      enabled: setting !== "off",
    })),
    combine,
  });
  useLayoutEffect(
    () =>
      store.set(
        chapters.map((chapter, at) => ({
          chapter,
          verses: versesOf.get(chapter),
          originals: studies.get(chapter)?.originals,
          lxx: studies.get(chapter)?.lxx,
          data: data[at],
        })),
      ),
    [store, chapters, versesOf, studies, data],
  );
  const entries = useMemo(
    () =>
      mergeLegendEntries(
        chapters.map((chapter, at) => ({
          chapter,
          entries: speakerLegendEntries(data[at], setting === "jesus", i18n.language),
        })),
      ),
    [chapters, data, setting, i18n.language],
  );
  const loaded = chapters.length > 0 && data.every((d) => d !== undefined);
  const status = loaded ? ("ready" as const) : isError ? ("error" as const) : ("loading" as const);
  return { entries, status, retry };
}
