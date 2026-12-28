import { memo, useSyncExternalStore } from "react";
import { ColorTagLayer } from "@/components/ColorTagLayer";
import type { ColorTagStore } from "@/lib/colorLayers/store";

/**
 * The surface behind one verse of the running text (roadmap 0044.5f): first child of `.verse-main`. Subscribes to the
 * tags of its verse only, so words and the page never render for them.
 */
export const VerseColorTags = memo(function VerseColorTags({
  store,
  verse,
  throughGaps,
}: {
  store: ColorTagStore;
  verse: number;
  /** Nothing opened stands between this verse and the next one. */
  throughGaps: boolean;
}) {
  const surface = useSyncExternalStore(store.subscribe, () => store.surfaceOf(verse));
  if (!surface) return null;
  return (
    <ColorTagLayer
      runs={surface.runs}
      first={surface.first}
      words=":scope > p > [data-word-key]"
      throughGaps={throughGaps}
      lazy
    />
  );
});
