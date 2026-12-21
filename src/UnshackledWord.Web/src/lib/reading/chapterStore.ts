import type { ChapterReading, MarkResponse } from "./api";

/** Verses `from`..`to` (either order) that a running drag shows as `read`, before anything is saved. */
interface Draft {
  from: number;
  to: number;
  read: boolean;
}

export interface ReadingChange {
  verses: number[];
  read: boolean;
}

export interface ChapterStoreOptions {
  save: (change: ReadingChange, passId: number | undefined) => Promise<MarkResponse>;
  /** a save failed; the caller reloads the chapter */
  onError: (error: unknown) => void;
}

/**
 * Read verses of one chapter, kept outside React so that a tick re-renders only the verse columns whose state changed
 * (`useSyncExternalStore` with a boolean per verse), never the page. Changes show at once; saves run one after another.
 */
export class ChapterReadingStore {
  private read = new Set<number>();
  private passId: number | undefined;
  private draft: Draft | undefined;
  private listeners = new Set<() => void>();
  private queue: Promise<void> = Promise.resolve();
  private pending = 0;
  private edits = 0;
  private change: ReadingChange | undefined;
  private verses: readonly number[] = [];
  private highlighted: ReadonlySet<number> = new Set();
  private resume: number | undefined;

  constructor(private readonly options: ChapterStoreOptions) {}

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  isRead(verse: number): boolean {
    const { draft } = this;
    if (
      draft &&
      verse >= Math.min(draft.from, draft.to) &&
      verse <= Math.max(draft.from, draft.to)
    ) {
      return draft.read;
    }
    return this.read.has(verse);
  }

  /** The verses the reader shows, ascending; needed for runs and the resume point. */
  setVerses(verses: readonly number[]): void {
    this.verses = verses;
    this.emit();
  }

  /** First unread verse ("Lesestelle"); undefined when the chapter is read. */
  resumePoint = (): number | undefined => this.resume;

  /** The unread run that ends at `verse`; empty when the verse is read. An earlier gap is not part of it. */
  runTo(verse: number): number[] {
    const end = this.verses.indexOf(verse);
    let start = end + 1;
    while (start > 0 && !this.isRead(this.verses[start - 1] as number)) start--;
    return this.verses.slice(start, end + 1);
  }

  /** Verses shown as "would be marked" while an action is hovered or focused; nothing is changed. */
  highlight(verses: readonly number[]): void {
    if (verses.length === 0 && this.highlighted.size === 0) return;
    this.highlighted = new Set(verses);
    this.emit();
  }

  isHighlighted(verse: number): boolean {
    return this.highlighted.has(verse);
  }

  /** The last change of the reader (not of an undo); a new object per change. */
  lastChange = (): ReadingChange | undefined => this.change;

  /** Take this before a request and pass it to `load`: an answer that is older than a tick must not remove the tick. */
  editStamp = (): number => this.edits;

  load(chapter: ChapterReading, stamp: number): void {
    if (this.pending > 0 || stamp !== this.edits || this.draft) return;
    this.read = new Set(chapter.verses);
    this.passId = chapter.passId;
    this.emit();
  }

  preview(from: number, to: number, read: boolean): void {
    this.draft = { from, to, read };
    this.emit();
  }

  cancelPreview(): void {
    this.draft = undefined;
    this.emit();
  }

  /** Marks or unmarks verses; those already in that state are left out. */
  mark(verses: readonly number[], read: boolean): void {
    this.draft = undefined;
    const change = { verses: verses.filter((v) => this.read.has(v) !== read), read };
    if (change.verses.length > 0) {
      this.change = change;
      this.apply(change);
    }
    this.emit();
  }

  undo(change: ReadingChange): void {
    if (this.change === change) this.change = undefined;
    this.apply({ verses: change.verses, read: !change.read });
    this.emit();
  }

  private apply(change: ReadingChange): void {
    for (const verse of change.verses) {
      if (change.read) this.read.add(verse);
      else this.read.delete(verse);
    }
    this.edits++;
    this.pending++;
    this.queue = this.queue.then(async () => {
      let failure: { error: unknown } | undefined;
      try {
        const answer = await this.options.save({ ...change }, this.passId);
        this.passId = answer.passId ?? this.passId;
        // another device may have ticked some of them already: undo must not remove those
        change.verses = answer.changed;
      } catch (error) {
        failure = { error };
      }
      this.pending--;
      if (failure) this.options.onError(failure.error);
    });
  }

  private emit(): void {
    this.resume = this.verses.find((verse) => !this.isRead(verse));
    for (const listener of this.listeners) listener();
  }
}
