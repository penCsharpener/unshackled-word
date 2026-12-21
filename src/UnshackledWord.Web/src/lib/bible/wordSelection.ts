import type { HighlightKind, VerseWords, WordToken } from "./types";
import { buildHighlights, wordKey } from "./words";

/** A word of the shown chapter; the same object until the chapter words change. */
export interface ReaderWordRef {
  /** `wordKey` of the word */
  key: string;
  verse: number;
  word: WordToken;
  verseWords: WordToken[];
}

/**
 * How a word is marked: `open` = its detail is shown, `phrase` = translated from the same original word as the open one,
 * `strongs` = shares a Strong's number with the open one, `same` / `related` = the same for the hovered word while
 * nothing is open.
 */
export type WordMark = "open" | "phrase" | "strongs" | HighlightKind;

const RECENT_MAX = 3;

/** Words of the base text have a detail through their Elb1871 id, words of a revised verse through their revision word id. */
export const hasWordDetail = (word: WordToken) => word.id > 0 || word.revisionWordId !== undefined;

/**
 * Open and hovered word of the reader, kept outside React (like `ChapterReadingStore`): each word subscribes to its own
 * mark, so selecting or hovering re-renders only the words whose marking changes, never the page.
 */
export class WordSelectionStore {
  private words: ReaderWordRef[] = [];
  private byKey = new Map<string, ReaderWordRef>();
  private verses: readonly VerseWords[] = [];
  private openRef: ReaderWordRef | undefined;
  private hoverRef: ReaderWordRef | undefined;
  private recentRefs: readonly ReaderWordRef[] = [];
  private phrase: ReadonlySet<string> = new Set();
  private marks: ReadonlyMap<string, WordMark> = new Map();
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  selected = (): ReaderWordRef | undefined => this.openRef;
  hovered = (): ReaderWordRef | undefined => this.hoverRef;
  /** "Zuletzt": the words opened before the open one, latest first. */
  recent = (): readonly ReaderWordRef[] => this.recentRefs;
  markOf = (key: string): WordMark | undefined => this.marks.get(key);

  /** The shown words. A word that is no longer shown (other chapter or wording) is closed and forgotten. */
  setVerses(verses: readonly VerseWords[]): void {
    if (verses === this.verses) return;
    this.verses = verses;
    this.words = verses.flatMap((v) =>
      v.words
        .filter(hasWordDetail)
        .map((word) => ({ key: wordKey(word), verse: v.verse, word, verseWords: v.words })),
    );
    this.byKey = new Map(this.words.map((w) => [w.key, w]));
    const again = (ref: ReaderWordRef | undefined) => ref && this.byKey.get(ref.key);
    this.openRef = again(this.openRef);
    this.hoverRef = again(this.hoverRef);
    this.recentRefs = this.recentRefs.map(again).filter((w) => w !== undefined);
    if (!this.openRef) this.phrase = new Set();
    this.update();
  }

  select(key: string): void {
    const next = this.byKey.get(key);
    if (!next || next === this.openRef) return;
    this.remember(next);
    this.openRef = next;
    this.phrase = new Set();
    this.update();
  }

  close(): void {
    if (!this.openRef) return;
    this.remember();
    this.openRef = undefined;
    this.phrase = new Set();
    this.update();
  }

  /** A click on the open word closes it. */
  toggle(key: string): void {
    if (this.openRef?.key === key) this.close();
    else this.select(key);
  }

  /** The word before or after the open one, also in the neighbouring verse. */
  neighbour(step: -1 | 1): ReaderWordRef | undefined {
    return this.openRef && this.words[this.words.indexOf(this.openRef) + step];
  }

  hover(key: string | undefined): void {
    const next = key === undefined ? undefined : this.byKey.get(key);
    if (next === this.hoverRef) return;
    this.hoverRef = next;
    this.update();
  }

  /** Word ids translated together with the word `key`, known once its detail is loaded (`phraseWordIds`). */
  setPhrase(key: string, ids: ReadonlySet<number>): void {
    if (this.openRef?.key !== key) return;
    const revised = this.openRef.word.revisionWordId !== undefined;
    // the ids of a detail are of one kind: revision word ids for a revised verse, else Elb1871 ids
    this.phrase = new Set([...ids].map((id) => (revised ? `r${id}` : `b${id}`)));
    this.update();
  }

  private remember(next?: ReaderWordRef): void {
    this.recentRefs = [...(this.openRef ? [this.openRef] : []), ...this.recentRefs]
      .filter((w, index, all) => w !== next && all.indexOf(w) === index)
      .slice(0, RECENT_MAX);
  }

  private update(): void {
    const marks = new Map<string, WordMark>();
    const active = this.openRef ?? this.hoverRef;
    for (const [key, kind] of buildHighlights(active?.word, this.verses)) {
      marks.set(key, this.openRef ? "strongs" : kind);
    }
    for (const key of this.phrase) marks.set(key, "phrase");
    if (this.openRef) marks.set(this.openRef.key, "open");
    this.marks = marks;
    for (const listener of this.listeners) listener();
  }
}
