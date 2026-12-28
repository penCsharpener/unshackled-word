import {
  type FocusEvent,
  type MouseEvent,
  memo,
  type PointerEvent,
  useCallback,
  useSyncExternalStore,
} from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { type ActiveVerseStore, useIsActiveVerse } from "@/lib/bible/activeVerse";
import type { BookLineItem } from "@/lib/bible/bookLayout";
import type { SpeakerStore } from "@/lib/bible/speakers";
import type { WordToken } from "@/lib/bible/types";
import { hasWordDetail, type WordSelectionStore } from "@/lib/bible/wordSelection";
import { wordKey } from "@/lib/bible/words";
import type { BookColorTagStore } from "@/lib/colorLayers/store";
import { PAINT_HANDLE } from "@/lib/reading/useRangePaint";
import { BookSelectionAction } from "./BookSelectionAction";
import type { BookMarkStore } from "./bookMarks";
import { type BookReadingStore, bookVerseKey, HIGHLIGHTED, READ, RESUME } from "./bookReading";
import { wordClasses } from "./ReaderWord";

/**
 * The word data behind the words of the laid out book (by their index there), for the chapters loaded so far. Outside
 * React like `WordSelectionStore`: a chapter arriving re-renders its words, not the pages.
 */
export class BookTokenStore {
  private tokens: ReadonlyMap<number, WordToken> = new Map();
  private indexes: ReadonlyMap<string, number> = new Map();
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  get = (index: number): WordToken | undefined => this.tokens.get(index);
  indexOf = (key: string): number | undefined => this.indexes.get(key);

  set(tokens: ReadonlyMap<number, WordToken>): void {
    this.tokens = tokens;
    this.indexes = new Map([...tokens].map(([index, word]) => [wordKey(word), index]));
    for (const listener of this.listeners) listener();
  }
}

/** Handlers of the reader; stable functions. */
export interface BookWordEvents {
  click: (event: MouseEvent<HTMLElement>, word: WordToken, index: number) => void;
  pointerDown: (event: PointerEvent, index: number) => void;
  pointerMove: (event: PointerEvent) => void;
  pointerEnter: (event: PointerEvent, index: number) => void;
  contextMenu: (event: MouseEvent) => void;
  hover: (event: MouseEvent | FocusEvent, key: string) => void;
  unhover: () => void;
}

/** The rest of a broken word: the same word once more, only for the pointer. */
export const REST_OF_WORD = { "aria-hidden": true, tabIndex: -1 } as const;

export interface BookWordButtonProps {
  tokens: BookTokenStore;
  words: WordSelectionStore;
  marks: BookMarkStore;
  speakers: SpeakerStore;
  /** Bold and italic of a colour tag; all other marks are drawn behind the column. */
  tags: Pick<BookColorTagStore, "subscribe" | "lettersOf">;
  events: BookWordEvents;
  index: number;
  /** as laid out; the word is plain text until its chapter is loaded */
  text: string;
  /** the word is broken over two lines (`BookLineItem`) */
  part?: BookLineItem["part"];
  /**
   * The word stands in the side pane (German while the original text is on the pages): the same word without what belongs
   * to the page only (`data-word-index`, the action of a selection).
   */
  pane?: boolean;
  detailId: string;
  /** accessible name of a word; stable until the language changes */
  label: (word: string) => string;
}

/**
 * One word of a page: no padding and nothing of its own that takes room, so it stands where the line breaking put the
 * text. It subscribes to its own mark.
 */
export const BookWordButton = memo(function BookWordButton({
  tokens,
  words,
  marks,
  speakers,
  tags,
  events,
  index,
  text,
  part,
  pane = false,
  detailId,
  label,
}: BookWordButtonProps) {
  const word = useSyncExternalStore(
    tokens.subscribe,
    useCallback(() => tokens.get(index), [tokens, index]),
  );
  const key = word && wordKey(word);
  const mark = useSyncExternalStore(words.subscribe, () =>
    key === undefined ? undefined : words.markOf(key),
  );
  const speaker = useSyncExternalStore(speakers.subscribe, () =>
    key === undefined ? undefined : speakers.colorOf(key),
  );
  const letters = useSyncExternalStore(tags.subscribe, () =>
    key === undefined ? "" : tags.lettersOf(key),
  );
  const page = useSyncExternalStore(marks.subscribe, () => marks.page(index));
  const passage = useSyncExternalStore(marks.subscribe, () => marks.inPassage(index));
  const link = useSyncExternalStore(marks.subscribe, () => marks.carriesLink(index));
  const action = useSyncExternalStore(marks.subscribe, () => marks.action(index));
  if (!word || key === undefined) return text;
  const hasDetail = hasWordDetail(word);
  const open = mark === "open";
  // the passage lies under every other marking
  const inPassage = passage && page === undefined && (mark === undefined || mark === "strongs");
  const button = (
    <Button
      variant="inline"
      data-speaker={speaker}
      data-word-trigger=""
      data-word-key={key}
      data-word-index={pane ? undefined : index}
      data-elb-word-id={!pane && word.revisionWordId === undefined ? word.id : undefined}
      aria-haspopup={hasDetail ? "dialog" : undefined}
      aria-expanded={hasDetail ? open : undefined}
      aria-controls={open ? detailId : undefined}
      aria-label={label(word.text)}
      {...(part === "end" && REST_OF_WORD)}
      data-selected={page === "note" ? "" : undefined}
      data-tsk-link={link ? "" : undefined}
      onClick={(e) => events.click(e, word, index)}
      onPointerDown={(e) => events.pointerDown(e, index)}
      onPointerMove={events.pointerMove}
      onPointerEnter={(e) => events.pointerEnter(e, index)}
      onContextMenu={events.contextMenu}
      {...(hasDetail &&
        word.senses.length > 0 && {
          onMouseEnter: (e: MouseEvent) => events.hover(e, key),
          onMouseLeave: events.unhover,
          onFocus: (e: FocusEvent) => events.hover(e, key),
          onBlur: events.unhover,
        })}
      className={`p-0! ${wordClasses(page, mark, link)} ${inPassage ? "book-passage bg-mark-passage" : ""} ${letters}`}
    >
      {text}
    </Button>
  );
  return action && !pane && part !== "start" ? (
    <>
      {button}
      <BookSelectionAction {...action} />
    </>
  ) : (
    button
  );
});

export interface BookVerseNumberProps {
  /** the active verse of the book (`bookVerseKey`) */
  active: ActiveVerseStore;
  /** reading progress; a verse it has is ticked by its number (`useRangePaint` around the pages) */
  reading: BookReadingStore;
  chapter: number;
  verse: number;
  /** the verse number, or the chapter number that stands for verse 1 */
  label: number;
  /** a word of the line; stable */
  onSelect: (index: number, verse: number) => void;
  index: number;
}

/**
 * A verse number in the margin, as in the running text: with reading progress it ticks its verse, without it makes its
 * verse the active one.
 */
export const BookVerseNumber = memo(function BookVerseNumber({
  active,
  reading,
  chapter,
  verse,
  label,
  onSelect,
  index,
}: BookVerseNumberProps) {
  const { t } = useTranslation();
  const key = bookVerseKey(chapter, verse);
  const current = useIsActiveVerse(active, key);
  const state = useSyncExternalStore(
    reading.subscribe,
    useCallback(() => reading.state(key), [reading, key]),
  );
  const tracked = state !== undefined;
  const read = tracked && (state & READ) !== 0;
  return (
    <Button
      variant="inline"
      data-verse={`${chapter}:${verse}`}
      data-verse-key={key}
      aria-current={current ? "true" : undefined}
      {...(tracked
        ? {
            [PAINT_HANDLE]: key,
            "aria-pressed": read,
            "aria-label": t("reading.verse", { verse }),
            "data-reading-preview": (state & HIGHLIGHTED) !== 0 ? "" : undefined,
            "data-reading-resume": (state & RESUME) !== 0 ? "" : undefined,
          }
        : {
            "aria-label": t("bible.activeVerse.number", { verse }),
            title: t("bible.activeVerse.select"),
            onClick: () => onSelect(index, verse),
          })}
      className="book-number p-0!"
    >
      {label}
    </Button>
  );
});
