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
import type { WordToken } from "@/lib/bible/types";
import { hasWordDetail, type WordSelectionStore } from "@/lib/bible/wordSelection";
import { wordKey } from "@/lib/bible/words";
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
  click: (event: MouseEvent<HTMLElement>, word: WordToken) => void;
  pointerDown: (event: PointerEvent) => void;
  hover: (event: MouseEvent | FocusEvent, key: string) => void;
  unhover: () => void;
}

export interface BookWordButtonProps {
  tokens: BookTokenStore;
  words: WordSelectionStore;
  events: BookWordEvents;
  index: number;
  /** as laid out; the word is plain text until its chapter is loaded */
  text: string;
  detailId: string;
}

/**
 * One word of a page: no padding and nothing of its own that takes room, so it stands where the line breaking put the
 * text. It subscribes to its own mark.
 */
export const BookWordButton = memo(function BookWordButton({
  tokens,
  words,
  events,
  index,
  text,
  detailId,
}: BookWordButtonProps) {
  const { t } = useTranslation();
  const word = useSyncExternalStore(
    tokens.subscribe,
    useCallback(() => tokens.get(index), [tokens, index]),
  );
  const key = word && wordKey(word);
  const mark = useSyncExternalStore(words.subscribe, () =>
    key === undefined ? undefined : words.markOf(key),
  );
  if (!word || key === undefined) return text;
  const hasDetail = hasWordDetail(word);
  const open = mark === "open";
  return (
    <Button
      variant="inline"
      data-word-trigger=""
      data-word-key={key}
      data-word-index={index}
      data-elb-word-id={word.revisionWordId === undefined ? word.id : undefined}
      aria-haspopup={hasDetail ? "dialog" : undefined}
      aria-expanded={hasDetail ? open : undefined}
      aria-controls={open ? detailId : undefined}
      aria-label={t("bible.wordDetail.trigger", { word: word.text })}
      onClick={(e) => events.click(e, word)}
      onPointerDown={events.pointerDown}
      {...(hasDetail &&
        word.senses.length > 0 && {
          onMouseEnter: (e: MouseEvent) => events.hover(e, key),
          onMouseLeave: events.unhover,
          onFocus: (e: FocusEvent) => events.hover(e, key),
          onBlur: events.unhover,
        })}
      className={`p-0! ${wordClasses(undefined, mark)}`}
    >
      {text}
    </Button>
  );
});

/** Key of a verse of the book in the store of the marked margin number. */
export const bookVerseKey = (chapter: number, verse: number) => chapter * 1000 + verse;

export interface BookVerseNumberProps {
  /** the active verse of the book (`bookVerseKey`) */
  active: ActiveVerseStore;
  chapter: number;
  verse: number;
  /** the verse number, or the chapter number that stands for verse 1 */
  label: number;
  /** a word of the line; stable */
  onSelect: (index: number, verse: number) => void;
  index: number;
}

/** A verse number in the margin: it makes its verse the active one. */
export const BookVerseNumber = memo(function BookVerseNumber({
  active,
  chapter,
  verse,
  label,
  onSelect,
  index,
}: BookVerseNumberProps) {
  const { t } = useTranslation();
  const current = useIsActiveVerse(active, bookVerseKey(chapter, verse));
  return (
    <Button
      variant="inline"
      data-verse={`${chapter}:${verse}`}
      aria-current={current ? "true" : undefined}
      aria-label={t("bible.activeVerse.number", { verse })}
      title={t("bible.activeVerse.select")}
      className="p-0!"
      onClick={() => onSelect(index, verse)}
    >
      {label}
    </Button>
  );
});
