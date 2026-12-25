import { useCallback, useSyncExternalStore } from "react";

/** Verse of a link such as `#v5`. */
export const verseOfHash = (hash: string): number | undefined =>
  /^#v\d+$/.test(hash) ? Number(hash.slice(2)) : undefined;

/**
 * The verse whose study data a side column shows, for one chapter. Kept outside React (like `WordSelectionStore`): a verse
 * row subscribes to its own state, so choosing a verse re-renders only the two rows that change and the pane.
 */
export class ActiveVerseStore {
  private verses: readonly number[] = [];
  private listeners = new Set<() => void>();

  constructor(private current = 1) {}

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  verse = (): number => this.current;
  isActive = (verse: number): boolean => this.current === verse;

  /** The verses of the loaded chapter; a verse it does not have gives way to the first one. */
  setVerses(verses: readonly number[]): void {
    this.verses = verses;
    const first = verses[0];
    if (first !== undefined && !verses.includes(this.current)) this.select(first);
  }

  /** The verse before (-1) or after (+1) the active one; `undefined` at the ends of the chapter. */
  neighbour(step: -1 | 1): number | undefined {
    return this.verses[this.verses.indexOf(this.current) + step];
  }

  select(verse: number): void {
    if (verse === this.current) return;
    if (this.verses.length > 0 && !this.verses.includes(verse)) return;
    this.current = verse;
    this.reveal();
  }

  /** Tells the listeners again, e.g. when the active verse is chosen once more: lists scroll to it. */
  reveal(): void {
    for (const listener of this.listeners) listener();
  }
}

/** Subscribes to the state of one verse only. */
export const useIsActiveVerse = (store: ActiveVerseStore, verse: number): boolean =>
  useSyncExternalStore(
    store.subscribe,
    useCallback(() => store.isActive(verse), [store, verse]),
  );
