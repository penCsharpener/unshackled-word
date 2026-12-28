import { memo, useCallback, useMemo, useSyncExternalStore } from "react";
import { ColorTagLayer } from "@/components/ColorTagLayer";
import type { ColumnWords } from "@/lib/bible/colorMeasure";
import type { BookColorTagStore } from "@/lib/colorLayers/store";

/** The margin line runs between the text and the verse numbers, which leaves it less room than in the running text. */
const MARGIN_GAP = [0.16, 0.17] as const;

/**
 * The surface behind one book column (roadmap 0044.7f): first child of `.book-column`. Subscribes to the tags of its
 * words only, so words and pages never render for them.
 */
export const BookColumnTags = memo(function BookColumnTags({
  store,
  first,
  last,
  cutStart,
  cutEnd,
  original,
  margin,
  pointed,
}: ColumnWords & { store: BookColorTagStore; margin: "left" | "right"; pointed?: boolean }) {
  const runs = useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.surfaceOf(first, last), [store, first, last]),
  );
  const column = useMemo(
    () => ({ first, last, cutStart, cutEnd, original }),
    [first, last, cutStart, cutEnd, original],
  );
  if (!runs) return null;
  return (
    <ColorTagLayer
      runs={runs}
      column={column}
      marginSide={margin}
      marginGap={MARGIN_GAP}
      underlines={2}
      pointed={pointed}
    />
  );
});

/**
 * The same behind one verse of the pane "Deutsch" beside the pages (roadmap 0044.9f): the German words `first` to `last`,
 * first child of a `relative` box.
 */
export const BookPaneTags = memo(function BookPaneTags({
  store,
  first,
  last,
}: {
  store: BookColorTagStore;
  first: number;
  last: number;
}) {
  const runs = useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.surfaceOf(first, last), [store, first, last]),
  );
  if (!runs) return null;
  return <ColorTagLayer runs={runs} first={first} words="[data-word-key]" lazy />;
});
