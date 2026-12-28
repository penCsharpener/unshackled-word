import { memo, useLayoutEffect } from "react";
import { type OriginalTagStore, originalRuns } from "@/lib/colorLayers/originalTags";
import type { BookColorTagStore } from "@/lib/colorLayers/store";
import { type PageOriginalWord, placedOriginalWords } from "./originalTagWords";
import type { ChapterStudy } from "./useVisibleStudy";

/**
 * Fills the store of the columns with original text (roadmap 0044.9f) from the tags of the shown chapters. Renders
 * nothing, so arriving tags render only the column surfaces and the words with bold or italic.
 */
export const BookOriginalTags = memo(function BookOriginalTags({
  source,
  store,
  words,
  studies,
}: {
  source: OriginalTagStore;
  store: BookColorTagStore;
  words: readonly PageOriginalWord[];
  studies: ReadonlyMap<number, ChapterStudy>;
}) {
  useLayoutEffect(() => {
    const placed = placedOriginalWords(words, studies);
    const update = () => {
      const { runs, letters } = originalRuns(placed, source.of);
      store.show(
        runs,
        new Map([...letters].map(([index, classes]) => [String(words[index]?.id), classes])),
      );
    };
    update();
    return source.subscribe(update);
  }, [source, store, words, studies]);
  // the layer is off: nothing stays on the columns
  useLayoutEffect(() => () => store.show([], new Map()), [store]);
  return null;
});
