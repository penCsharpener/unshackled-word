import { useQuery } from "@tanstack/react-query";
import { use, useMemo, useSyncExternalStore } from "react";
import type { PlacedRun } from "@/lib/bible/colorShapes";
import { chapterOriginalsQuery } from "@/lib/bible/sidePanel";
import type { VerseMappingOriginalWord } from "@/lib/bible/types";
import { OriginalTagsContext, originalPlaces, originalRuns } from "./originalTags";

/** Where a shown list of original words stands. */
export interface OriginalTagAt {
  bookId: number;
  chapter: number;
  verse: number;
}

export interface OriginalTags {
  /** For `ColorTagLayer`, over the words in the order of `shown`; undefined without a mark. */
  runs?: readonly PlacedRun[];
  /** Bold and italic by word id. */
  letters: ReadonlyMap<number, string>;
}

const NONE: OriginalTags = { letters: new Map() };
const noSubscription = () => () => {};

/**
 * The colour tags of the chosen layer on the original words of one verse (roadmap 0044.9f). `all` are all words of the
 * verse (they give the occurrence), `shown` those on screen. A Septuagint word takes the tags of its linked Hebrew words.
 */
export function useOriginalTags(
  all: readonly VerseMappingOriginalWord[],
  shown: readonly VerseMappingOriginalWord[],
  at: OriginalTagAt | undefined,
): OriginalTags {
  const store = use(OriginalTagsContext);
  const chapterTags = useSyncExternalStore(
    store?.subscribe ?? noSubscription,
    () => (at && store?.of(at.chapter)) || undefined,
  );
  const lxx = all.some((word) => word.lxx);
  const hebrew = useQuery({
    ...chapterOriginalsQuery(at?.bookId ?? 0, at?.chapter ?? 0),
    enabled: lxx && !!chapterTags,
  }).data;
  const verse = at?.verse;
  const chapter = at?.chapter;
  // `shown` is a new array on every render, its words are not
  const key = shown.map((word) => word.id).join();
  // biome-ignore lint/correctness/useExhaustiveDependencies: `key` stands for `shown`
  return useMemo(() => {
    if (!chapterTags || verse === undefined || chapter === undefined) return NONE;
    // tagged words of the verse: the Hebrew ones a Septuagint word renders, else the words themselves
    const places = originalPlaces(
      lxx ? (hebrew?.verses ?? []) : [{ verse, words: [...all], links: [] }],
    );
    const { runs, letters } = originalRuns(
      shown.map((word) => ({
        chapter,
        verse,
        places: (word.lxx ? word.lxx.tagHebrewWordIds : [word.id]).flatMap(
          (id) => places.get(id) ?? [],
        ),
      })),
      () => chapterTags,
    );
    return {
      runs: runs.length > 0 ? runs : undefined,
      letters: new Map([...letters].map(([index, classes]) => [shown[index]?.id ?? 0, classes])),
    };
  }, [chapterTags, chapter, verse, lxx, hebrew, all, key]);
}
