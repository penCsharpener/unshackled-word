import { memo, useEffect, useMemo } from "react";
import type { ChapterReadingStore } from "@/lib/reading/chapterStore";
import { type ChapterReadingHandle, useChapterReading } from "@/lib/reading/useChapterReading";
import type { RangePaintTarget } from "@/lib/reading/useRangePaint";
import { useReadingToasts } from "@/lib/reading/useReadingToasts";

/** Key of a verse of the book, for the margin numbers. */
export const bookVerseKey = (chapter: number, verse: number) => chapter * 1000 + verse;
const chapterOf = (key: number) => Math.floor(key / 1000);
const verseOf = (key: number) => key % 1000;

/** Bits of `BookReadingStore.state`. */
export const READ = 1;
export const HIGHLIGHTED = 2;
export const RESUME = 4;

/**
 * The reading progress of the chapters on screen as one, addressed by `bookVerseKey`; each chapter keeps its own
 * `ChapterReadingStore`, the same as in the running text.
 */
export class BookReadingStore implements RangePaintTarget {
  private chapters = new Map<number, { store: ChapterReadingStore; off: () => void }>();
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  private emit = () => {
    for (const listener of this.listeners) listener();
  };

  set(chapter: number, store: ChapterReadingStore | undefined): void {
    this.chapters.get(chapter)?.off();
    if (store) this.chapters.set(chapter, { store, off: store.subscribe(this.emit) });
    else this.chapters.delete(chapter);
    this.emit();
  }

  /** `undefined` while the progress of the chapter is not shown: the number then chooses its verse. */
  state(key: number): number | undefined {
    const store = this.chapters.get(chapterOf(key))?.store;
    if (!store) return undefined;
    const verse = verseOf(key);
    return (
      (store.isRead(verse) ? READ : 0) |
      (store.isHighlighted(verse) ? HIGHLIGHTED : 0) |
      (store.resumeLine() === verse ? RESUME : 0)
    );
  }

  isRead = (key: number) => ((this.state(key) ?? 0) & READ) !== 0;

  preview(from: number, to: number, read: boolean): void {
    const low = Math.min(from, to);
    const high = Math.max(from, to);
    for (const [chapter, { store }] of this.chapters) {
      if (chapter < chapterOf(low) || chapter > chapterOf(high)) store.cancelPreview();
      else {
        store.preview(
          chapter === chapterOf(low) ? verseOf(low) : 0,
          chapter === chapterOf(high) ? verseOf(high) : 999,
          read,
        );
      }
    }
  }

  cancelPreview(): void {
    for (const { store } of this.chapters.values()) store.cancelPreview();
  }

  mark(keys: readonly number[], read: boolean): void {
    this.cancelPreview();
    for (const [chapter, { store }] of this.chapters) {
      const verses = keys.filter((k) => chapterOf(k) === chapter).map(verseOf);
      if (verses.length > 0) store.mark(verses, read);
    }
  }
}

/** Undo and failed saves, as in the running text. */
function Toasts({ reading }: { reading: ChapterReadingHandle }) {
  useReadingToasts(reading);
  return null;
}

/** Loads the reading progress of one chapter into the store of the book; renders nothing but its toasts. */
export const BookChapterReading = memo(function BookChapterReading({
  bookId,
  chapter,
  verses,
  store,
}: {
  bookId: number;
  chapter: number;
  verses: readonly number[];
  store: BookReadingStore;
}) {
  const ref = useMemo(() => ({ bookId, chapter }), [bookId, chapter]);
  const { reading } = useChapterReading(ref, true, verses);
  useEffect(() => {
    if (!reading) return;
    store.set(chapter, reading.store);
    return () => store.set(chapter, undefined);
  }, [reading, store, chapter]);
  return reading ? <Toasts reading={reading} /> : null;
});
