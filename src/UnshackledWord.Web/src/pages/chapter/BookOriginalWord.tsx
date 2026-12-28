import {
  type FocusEvent,
  type MouseEvent,
  memo,
  type PointerEvent,
  useCallback,
  useSyncExternalStore,
} from "react";
import { Button } from "@/components/Button";
import { VARIANT_MARK } from "@/components/OriginalVerse";
import type { BookLineItem } from "@/lib/bible/bookLayout";
import type { OriginalCardStore } from "@/lib/bible/originalCard";
import { originalSpeakerKey, type SpeakerStore } from "@/lib/bible/speakers";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import type { BookColorTagStore } from "@/lib/colorLayers/store";

/** Handlers of the reader; stable functions. */
export interface BookOriginalEvents {
  click: (event: MouseEvent<HTMLElement>, item: BookLineItem) => void;
  hover: (event: PointerEvent | FocusEvent, item: BookLineItem) => void;
  unhover: () => void;
}

/** Accessible names; stable until the language changes. */
export interface OriginalLabels {
  linked: (word: string) => string;
  own: (word: string) => string;
  partial: string;
}

export interface BookOriginalWordProps {
  /** Item of the laid out line; it has an id. */
  item: BookLineItem;
  words: WordSelectionStore;
  /** Speaker colours; an addition of the LXX has none. */
  speakers: SpeakerStore;
  /**
   * LXX: `chapter:verse` of the open Bible book, for the colour of a verse with one speaker; absent for a verse without
   * German words and for a word of another book on the page.
   */
  verseKey?: string;
  card: OriginalCardStore;
  events: BookOriginalEvents;
  /** Bold and italic of the colour tags (roadmap 0044.9f), by word id. */
  tags: Pick<BookColorTagStore, "subscribe" | "lettersOf">;
  /** Its place among the original words of the pages, for the column surface; absent for a word without tags. */
  tagIndex?: number;
  labels: OriginalLabels;
  /** Id of the word detail. */
  detailId: string;
  /** Id of the card of the word's own entry. */
  cardId: string;
}

/**
 * One word of the original text or the LXX on a page (roadmap 0042.6f). Like `BookWordButton` it takes no room of its own
 * and subscribes to its own mark. With `data-word-key` the word detail finds it as it finds the German word.
 */
export const BookOriginalWord = memo(function BookOriginalWord({
  item,
  words,
  speakers,
  verseKey,
  card,
  events,
  tags,
  tagIndex,
  labels,
  detailId,
  cardId,
}: BookOriginalWordProps) {
  const id = item.id ?? 0;
  const lxx = item.verse?.lxx === true;
  // LXX words have ids of their own and no German words
  const key = useSyncExternalStore(words.subscribe, () =>
    lxx ? undefined : words.germanKeyOf(id),
  );
  const mark = useSyncExternalStore(words.subscribe, () =>
    lxx ? undefined : words.markOfOriginal(id),
  );
  const speaker = useSyncExternalStore(speakers.subscribe, () => {
    if (item.addition) return undefined;
    return lxx ? speakers.colorOfLxx(id, verseKey) : speakers.colorOf(originalSpeakerKey(id));
  });
  const pinned = useSyncExternalStore(
    card.subscribe,
    useCallback(() => card.isOpen(id, lxx), [card, id, lxx]),
  );
  const letters = useSyncExternalStore(tags.subscribe, () => tags.lettersOf(String(id)));
  const linked = key !== undefined;
  const open = mark === "open" || pinned;
  const highlight = open ? "bg-mark-same" : mark === "linked" ? "bg-mark-linked" : "";
  return (
    <Button
      variant="inline"
      data-original-id={id}
      data-tag-index={tagIndex}
      data-speaker={speaker}
      data-word-key={key}
      data-word-trigger={linked ? "" : undefined}
      aria-haspopup={linked ? "dialog" : undefined}
      aria-expanded={open}
      aria-controls={open ? (pinned ? cardId : detailId) : undefined}
      aria-label={linked ? labels.linked(item.text) : labels.own(item.text)}
      title={item.partial && labels.partial}
      className={`p-0! ${item.partial ? VARIANT_MARK : ""} ${highlight} ${letters}`}
      onClick={(event) => events.click(event, item)}
      onPointerEnter={(event) => events.hover(event, item)}
      onPointerLeave={events.unhover}
      onFocus={(event) => events.hover(event, item)}
      onBlur={events.unhover}
    >
      {item.text}
    </Button>
  );
});
