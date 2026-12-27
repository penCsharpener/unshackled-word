/** An original word whose own entry is open on a page of the book view. */
export interface OpenOriginal {
  /** Id of the original word, or of the LXX word. */
  id: number;
  lxx: boolean;
  text: string;
  /** Verse the word stands in, for the chapter data of the original text. */
  bookId: number;
  chapter: number;
  verse: number;
  /** The word on the page: the card stands beside it. */
  element: HTMLElement;
  /** Opened with the keyboard: the card takes the focus. */
  focus: boolean;
}

/**
 * The entry of an original word without a German one, or of an LXX word, that is open on a page (roadmap 0042.6f). Outside
 * React like `WordSelectionStore`: opening it renders the card and the words concerned, not the page.
 */
export class OriginalCardStore {
  private current: OpenOriginal | undefined;
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  opened = (): OpenOriginal | undefined => this.current;
  isOpen = (id: number, lxx: boolean): boolean =>
    this.current?.id === id && this.current.lxx === lxx;

  /** A click on the open word closes it. */
  toggle(word: OpenOriginal): void {
    this.set(this.isOpen(word.id, word.lxx) ? undefined : word);
  }

  close = (): void => this.set(undefined);

  private set(next: OpenOriginal | undefined): void {
    if (next === this.current) return;
    this.current = next;
    for (const listener of this.listeners) listener();
  }
}
