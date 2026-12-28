import type { ChapterOriginalVerse, HighlightKind, VerseWords, WordToken } from "./types";
import { normalizeStrongs } from "./wordDetail";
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
 * nothing is open; `linked` = translated from the hovered original word.
 */
export type WordMark = "open" | "phrase" | "strongs" | "linked" | HighlightKind;

/** Marking of an original word: `open` = the open German word is mapped to it, `linked` = it belongs to the hovered word. */
export type OriginalMark = "open" | "linked";

const NO_LINKS: readonly ChapterOriginalVerse[] = [];
const NO_LXX: ReadonlyMap<number, readonly number[]> = new Map();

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
  private links: readonly ChapterOriginalVerse[] = NO_LINKS;
  /** hovering a German word marks its original words (only while the Grundtext is shown) */
  private followGerman = false;
  /** original word id -> keys of its German words, in the order of the text; and the other way round */
  private germanOf = new Map<number, string[]>();
  private originalsOf = new Map<string, number[]>();
  private hoveredOriginals: readonly number[] = [];
  private originalMarks: ReadonlyMap<number, OriginalMark> = new Map();
  /** original (Hebrew) word id -> ids of the Septuagint words that render it */
  private lxxOf = NO_LXX;
  private lxxMarks: ReadonlyMap<number, OriginalMark> = new Map();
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
  markOfOriginal = (id: number): OriginalMark | undefined => this.originalMarks.get(id);
  /** Septuagint words have ids of their own. */
  markOfLxx = (id: number): OriginalMark | undefined => this.lxxMarks.get(id);
  /** Key of the (first) German word an original word is mapped to. */
  germanKeyOf = (originalId: number): string | undefined => this.germanOf.get(originalId)?.[0];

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
    this.hoveredOriginals = [];
    this.connect();
    this.update();
  }

  /** The mapping of the chapter, once a panel with original words has loaded it. */
  setLinks(links: readonly ChapterOriginalVerse[] | undefined, followGerman: boolean): void {
    const next = links ?? NO_LINKS;
    if (next === this.links && followGerman === this.followGerman) return;
    this.links = next;
    this.followGerman = followGerman;
    this.connect();
    this.update();
  }

  /** The Septuagint words of the shown Hebrew words (`lxxWordsOfHebrew`), while the Septuagint is shown. */
  setLxxLinks(lxxOf: ReadonlyMap<number, readonly number[]> = NO_LXX): void {
    if (lxxOf === this.lxxOf) return;
    this.lxxOf = lxxOf;
    this.update();
  }

  /**
   * The links name Elb1871 words. A word of a revised verse counts as the same one only if it is still translated from the
   * same Strong's number, because the revision has its own mapping.
   */
  private connect(): void {
    this.germanOf = new Map();
    this.originalsOf = new Map();
    const verses = new Map(this.links.map((v) => [v.verse, v]));
    for (const { key, verse, word } of this.words) {
      const original = verses.get(verse);
      if (!original || word.id <= 0) continue;
      const strongs = new Set(word.senses.map((s) => normalizeStrongs(s.key)));
      for (const link of original.links) {
        if (link.germanId !== word.id) continue;
        if (word.revisionWordId !== undefined) {
          const raw = original.words.find((w) => w.id === link.originalId)?.strongs;
          const code = raw && normalizeStrongs(raw);
          if (!code || !strongs.has(code)) continue;
        }
        this.germanOf.set(link.originalId, [...(this.germanOf.get(link.originalId) ?? []), key]);
        this.originalsOf.set(key, [...(this.originalsOf.get(key) ?? []), link.originalId]);
      }
    }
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

  /** Original words under the pointer, or the Hebrew words of a hovered Septuagint word. */
  hoverOriginals(ids: readonly number[]): void {
    if (ids.length === 0 && this.hoveredOriginals.length === 0) return;
    this.hoveredOriginals = ids;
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
    const originals = new Map<number, OriginalMark>();
    const lxx = new Map<number, OriginalMark>();
    const markLxx = (id: number, mark: OriginalMark) => {
      for (const word of this.lxxOf.get(id) ?? []) lxx.set(word, mark);
    };
    const hovered =
      this.hoveredOriginals.length > 0 || !this.hoverRef
        ? this.hoveredOriginals
        : (this.originalsOf.get(this.hoverRef.key) ?? []);
    for (const id of hovered) markLxx(id, "linked");
    // without the Grundtext a hovered German word marks the Septuagint only
    for (const id of this.followGerman ? hovered : this.hoveredOriginals) {
      originals.set(id, "linked");
      for (const key of this.germanOf.get(id) ?? []) marks.set(key, "linked");
    }
    for (const key of this.phrase) marks.set(key, "phrase");
    if (this.openRef) {
      marks.set(this.openRef.key, "open");
      for (const id of this.originalsOf.get(this.openRef.key) ?? []) {
        originals.set(id, "open");
        markLxx(id, "open");
      }
    }
    this.marks = marks;
    this.originalMarks = originals;
    this.lxxMarks = lxx;
    for (const listener of this.listeners) listener();
  }
}
