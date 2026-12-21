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
  /** the read-through it was saved in, known with the answer */
  passId?: number;
}

export interface ChapterStoreOptions {
  save: (change: ReadingChange, passId: number | undefined) => Promise<MarkResponse>;
  /** a save failed; its ticks are taken back once the queue is empty */
  onError: (error: unknown) => void;
  /** what is shown may differ from the server: load the chapter again */
  reload?: () => void;
}

/**
 * Read verses of one chapter, kept outside React so that a tick re-renders only the verse columns whose state changed
 * (`useSyncExternalStore` with a boolean per verse), never the page. Changes show at once; saves run one after another.
 */
export class ChapterReadingStore {
  /** what is shown: saved verses plus the changes still waiting */
  private read = new Set<number>();
  /** what the server has, as far as it answered */
  private saved = new Set<number>();
  private passId: number | undefined;
  private draft: Draft | undefined;
  private listeners = new Set<() => void>();
  private queue: Promise<void> = Promise.resolve();
  private pending = 0;
  private edits = 0;
  private failed = false;
  private outdated = false;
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

  /** Verse with the resume line above it; none above the first verse of the chapter (not always verse 1), where it would say nothing. */
  resumeLine = (): number | undefined => (this.resume === this.verses[0] ? undefined : this.resume);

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
    if (this.pending > 0 || stamp !== this.edits || this.draft) {
      this.outdated = true;
      this.settle();
      return;
    }
    // another read-through is active now: "undo" of the ring must not reach into the old one
    if (chapter.passId !== this.passId) this.change = undefined;
    this.read = new Set(chapter.verses);
    this.saved = new Set(chapter.verses);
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
    this.settle();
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
    this.settle();
  }

  /** Takes a change back in the read-through it was made in, even if another one is shown by now. */
  undo(change: ReadingChange): void {
    if (this.change === change) this.change = undefined;
    this.apply({ verses: change.verses, read: !change.read, passId: change.passId }, change);
    this.emit();
  }

  /** `undone` is the change that this one takes back; its save may still be waiting in the queue. */
  private apply(change: ReadingChange, undone?: ReadingChange): void {
    const elsewhere = change.passId !== undefined && change.passId !== this.passId;
    if (!elsewhere) setAll(this.read, change);
    this.edits++;
    this.pending++;
    this.queue = this.queue.then(async () => {
      if (undone) {
        // verses that another device had ticked before stay ticked: only the server knows them
        if (undone.verses.length < change.verses.length) this.outdated = true;
        change.verses = undone.verses;
        change.passId = undone.passId;
      }
      try {
        if (change.verses.length > 0) await this.save(change, elsewhere);
      } catch (error) {
        // nothing was written, so there is nothing to take back either
        change.verses = [];
        if (this.change === change) this.change = undefined;
        this.failed = true;
        this.options.onError(error);
      }
      this.pending--;
      // an answer that was requested while this save was running may be from before it
      this.edits++;
      this.settle();
    });
  }

  private async save(change: ReadingChange, elsewhere: boolean): Promise<void> {
    const { verses, read } = change;
    const passId = change.passId ?? this.passId;
    const answer = await this.options.save({ verses, read }, passId);
    // another device may have ticked some of them already: undo must not remove those
    change.verses = answer.changed;
    change.passId = answer.passId ?? passId;
    if (elsewhere) return;
    this.passId = change.passId;
    setAll(this.saved, { verses, read });
  }

  /** Once no save is waiting: drop ticks that were not saved, and catch up on a reload that could not be used. */
  private settle(): void {
    if (this.pending > 0) return;
    if (this.failed) {
      this.failed = false;
      this.outdated = true;
      this.read = new Set(this.saved);
      this.emit();
    }
    if (this.outdated && !this.draft) {
      this.outdated = false;
      this.options.reload?.();
    }
  }

  private emit(): void {
    this.resume = this.verses.find((verse) => !this.isRead(verse));
    for (const listener of this.listeners) listener();
  }
}

function setAll(verses: Set<number>, change: ReadingChange): void {
  for (const verse of change.verses) {
    if (change.read) verses.add(verse);
    else verses.delete(verse);
  }
}
