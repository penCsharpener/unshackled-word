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
  margin,
}: ColumnWords & { store: BookColorTagStore; margin: "left" | "right" }) {
  const runs = useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.surfaceOf(first, last), [store, first, last]),
  );
  const column = useMemo(
    () => ({ first, last, cutStart, cutEnd }),
    [first, last, cutStart, cutEnd],
  );
  if (!runs) return null;
  return (
    <ColorTagLayer
      runs={runs}
      column={column}
      marginSide={margin}
      marginGap={MARGIN_GAP}
      underlines={2}
    />
  );
});
