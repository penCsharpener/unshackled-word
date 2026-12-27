import { queryOptions, useQuery } from "@tanstack/react-query";
import { useSyncExternalStore } from "react";
import { bibleApi } from "./api";
import { confirmedHebrewWordIds } from "./lxx";
import { assignSpeakerColors, type SpeakerColor } from "./speakerColors";
import type { SpeakerSetting } from "./speakerSetting";
import type {
  ChapterOriginalVerse,
  ChapterRef,
  GetSpeakerChapterResponse,
  LxxElbVerse,
  Speaker,
  SpeakerRange,
  VerseWords,
} from "./types";
import { wordKey } from "./words";

export const speakerKeys = {
  mine: (userId: number | undefined, bookId: number, chapter: number) =>
    ["speakers", "proposals", "mine", userId, bookId, chapter] as const,
  review: ["speakers", "proposals", "review"] as const,
  open: ["speakers", "open"] as const,
  chapter: (bookId: number, chapter: number, level: number) =>
    ["speakers", "chapter", bookId, chapter, level] as const,
};

export const speakerChapterQuery = (bookId: number, chapter: number, level: number) =>
  queryOptions({
    queryKey: speakerKeys.chapter(bookId, chapter, level),
    queryFn: ({ signal }) => bibleApi.speakerChapter(bookId, chapter, level, signal),
    staleTime: Number.POSITIVE_INFINITY,
  });

/** Who speaks in the chapter; asked for only while `enabled`: speaker colours on, or a word detail open. */
export function useChapterSpeakers(ref: ChapterRef | null, level: number, enabled: boolean) {
  return useQuery({
    ...speakerChapterQuery(ref?.bookId ?? 0, ref?.chapter ?? 0, level),
    enabled: enabled && ref !== null,
  });
}

/** Colours of the chapter: every speaker with a range, in German or original words, takes part. */
export function chapterSpeakerColors(
  data: GetSpeakerChapterResponse,
): ReadonlyMap<number, SpeakerColor> {
  const speaking = speakingIds(data);
  return assignSpeakerColors(data.speakers.filter((s) => speaking.has(s.id)));
}

/** Ids of the speakers with at least one German or original word. */
export function speakingIds(data: GetSpeakerChapterResponse): ReadonlySet<number> {
  return new Set(
    [...data.german, ...data.original, ...(data.originalShared ?? [])].map((r) => r.speakerId),
  );
}

/** Speakers of the running text in the order of their first appearance. */
export function germanSpeakers(data: GetSpeakerChapterResponse): Speaker[] {
  const speaking = new Set(data.german.map((r) => r.speakerId));
  return data.speakers.filter((s) => speaking.has(s.id));
}

export interface SpeakerLegendEntry {
  key: string;
  name: string;
  color: SpeakerColor;
  /** Two chapters in one legend: set where the name or the colour alone would mislead. */
  chapter?: number;
}

const nameOf = (speaker: Speaker, language: string) =>
  language.startsWith("de") ? speaker.nameDe : speaker.nameEn;

/** Entries of the legend: names in the order of their first appearance, with `jesusOnly` only Jesus. */
export function speakerLegendEntries(
  data: GetSpeakerChapterResponse | undefined,
  jesusOnly: boolean,
  language: string,
): SpeakerLegendEntry[] {
  if (!data) return [];
  const colors = chapterSpeakerColors(data);
  return germanSpeakers(data).flatMap((s) => {
    const color = colors.get(s.id) ?? "none";
    if (jesusOnly && color !== "jesus") return [];
    return [{ key: s.key, name: nameOf(s, language), color }];
  });
}

/**
 * One legend for the chapters on screen (book view). A speaker with the same colour in all of them is listed once; a
 * speaker gets its chapter number only if its colour differs between them or the colour belongs to two speakers.
 */
export function mergeLegendEntries(
  chapters: readonly { chapter: number; entries: readonly SpeakerLegendEntry[] }[],
): SpeakerLegendEntry[] {
  const merged = new Map<string, SpeakerLegendEntry & { chapter: number }>();
  for (const { chapter, entries } of chapters) {
    for (const entry of entries) {
      const id = `${entry.key}:${entry.color}`;
      if (!merged.has(id)) merged.set(id, { ...entry, chapter });
    }
  }
  const all = [...merged.values()];
  return all.map(({ chapter, ...entry }) => {
    const ambiguous = all.some(
      (other) =>
        (other.key === entry.key && other.color !== entry.color) ||
        // the neutral mark is shared by design
        (entry.color !== "none" && other.color === entry.color && other.key !== entry.key),
    );
    return ambiguous ? { ...entry, chapter } : entry;
  });
}

export interface WordSpeakerInfo {
  name: string;
  /** Only where the text shows the colour with the setting. */
  color?: SpeakerColor;
  /** Names of the others that may be speaking. */
  alternatives: string[];
}

/** Speaker of one German word for its detail; absent for the narrator and open words. */
export function wordSpeaker(
  data: GetSpeakerChapterResponse,
  verse: number,
  position: number,
  setting: SpeakerSetting,
  language: string,
): WordSpeakerInfo | undefined {
  const range = data.german.find(
    (r) => r.verse === verse && r.from <= position && position <= r.to,
  );
  const speaker = range && data.speakers.find((s) => s.id === range.speakerId);
  if (!range || !speaker) return undefined;
  const color = chapterSpeakerColors(data).get(speaker.id);
  const shown = setting === "all" || (setting === "jesus" && color === "jesus");
  return {
    name: nameOf(speaker, language),
    color: shown ? color : undefined,
    alternatives: (range.alternatives ?? []).flatMap((id) => {
      const other = data.speakers.find((s) => s.id === id);
      return other ? [nameOf(other, language)] : [];
    }),
  };
}

/** Store key of an original word (`chapterOriginals` id); German words use `wordKey`. */
export const originalSpeakerKey = (id: number) => `o${id}`;

/** One shown chapter: its German words, its original words and who speaks in it. */
export interface SpeakerChapter {
  /** Its number, for the colour of a whole verse (`colorOfLxx`). */
  chapter?: number;
  verses?: readonly VerseWords[];
  originals?: ReadonlyMap<number, ChapterOriginalVerse>;
  /** Only while the Septuagint is on the pages of the book view: its links colour single words. */
  lxx?: ReadonlyMap<number, LxxElbVerse>;
  data?: GetSpeakerChapterResponse;
}

interface WordSpeaker {
  speaker: Speaker;
  color: SpeakerColor;
}

/** Speaker ids of original words: the ranges, and the words of a shared position one by one. */
export function originalSpeakerIds(data: GetSpeakerChapterResponse | undefined) {
  const ranges = new Map<number, SpeakerRange[]>();
  for (const range of data?.original ?? []) {
    const list = ranges.get(range.verse);
    if (list) list.push(range);
    else ranges.set(range.verse, [range]);
  }
  const shared = new Map(
    data?.originalShared?.map((w) => [`${w.verse}:${w.position}:${w.occurrence}`, w.speakerId]),
  );
  /** `occurrence`: index of the word among those of its position. */
  return (verse: number, position: number, occurrence: number): number | undefined =>
    ranges.get(verse)?.find((r) => r.from <= position && position <= r.to)?.speakerId ??
    shared.get(`${verse}:${position}:${occurrence}`);
}

/** The speaker of every position of the ranges, verse by verse. */
function speakerAt(data: GetSpeakerChapterResponse, ranges: readonly SpeakerRange[]) {
  const colors = chapterSpeakerColors(data);
  const speakers = new Map(data.speakers.map((s) => [s.id, s]));
  const verses = new Map<number, SpeakerRange[]>();
  for (const range of ranges) {
    const list = verses.get(range.verse);
    if (list) list.push(range);
    else verses.set(range.verse, [range]);
  }
  return (verse: number, position: number): WordSpeaker | undefined => {
    const range = verses.get(verse)?.find((r) => r.from <= position && position <= r.to);
    const speaker = range && speakers.get(range.speakerId);
    const color = range && colors.get(range.speakerId);
    return speaker && color ? { speaker, color } : undefined;
  };
}

/**
 * Speaker of every shown word, kept outside React like the `WordSelectionStore`: each word subscribes to its own colour,
 * so arriving data renders only the words that get a speaker. Every chapter has its own colours.
 */
export class SpeakerStore {
  private words: ReadonlyMap<string, WordSpeaker> = new Map();
  private chapters: readonly SpeakerChapter[] = [];
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  colorOf = (key: string): SpeakerColor | undefined => this.words.get(key)?.color;
  /**
   * Colour of a word that renders several original words (Septuagint): only when all of them are shown with the same
   * speaker; none without words.
   */
  colorOfAll = (keys: readonly string[]): SpeakerColor | undefined => {
    const [first, ...rest] = keys.map((key) => this.words.get(key));
    const same = rest.every(
      (w) => w?.speaker.id === first?.speaker.id && w?.color === first?.color,
    );
    return same ? first?.color : undefined;
  };
  speakerOf = (key: string): Speaker | undefined => this.words.get(key)?.speaker;
  /**
   * A Septuagint word on a page: the colour of the Hebrew words it renders if they agree, otherwise that of its verse if all
   * German words have one speaker; else none (never guessed). Keys of its own: LXX ids are not Hebrew word ids.
   */
  colorOfLxx = (lxxWordId: number, verse: string | undefined): SpeakerColor | undefined =>
    this.words.get(`l${lxxWordId}`)?.color ??
    (verse === undefined ? undefined : this.words.get(`v${verse}`)?.color);

  /** The shown chapters; without speakers (not loaded) a chapter has no colours. */
  set(chapters: readonly SpeakerChapter[]): void {
    const unchanged =
      chapters.length === this.chapters.length &&
      chapters.every((c, at) => {
        const before = this.chapters[at];
        return (
          c.verses === before?.verses &&
          c.originals === before?.originals &&
          c.lxx === before?.lxx &&
          c.data === before?.data
        );
      });
    if (unchanged) return;
    this.chapters = chapters;
    const words = new Map<string, WordSpeaker>();
    for (const { chapter, verses, originals, lxx, data } of chapters) {
      if (!data) continue;
      const german = speakerAt(data, data.german);
      for (const { verse, words: tokens } of verses ?? []) {
        const found = tokens.map((word) => {
          const speaker = word.position === undefined ? undefined : german(verse, word.position);
          if (speaker) words.set(wordKey(word), speaker);
          return speaker;
        });
        const whole = same(found);
        if (whole && chapter !== undefined) words.set(`v${chapter}:${verse}`, whole);
      }
      const original = originalSpeakerIds(data);
      const colors = chapterSpeakerColors(data);
      const speakers = new Map(data.speakers.map((s) => [s.id, s]));
      for (const { verse, words: tokens } of originals?.values() ?? []) {
        const seen = new Map<number, number>();
        for (const word of tokens) {
          const occurrence = seen.get(word.position) ?? 0;
          seen.set(word.position, occurrence + 1);
          const id = original(verse, word.position, occurrence);
          const speaker = id === undefined ? undefined : speakers.get(id);
          const color = id === undefined ? undefined : colors.get(id);
          if (speaker && color) words.set(originalSpeakerKey(word.id), { speaker, color });
        }
      }
      for (const { units } of lxx?.values() ?? []) {
        for (const unit of units) {
          // an addition is not in the German text
          if (unit.isAddition) continue;
          for (const word of unit.words) {
            const linked = same(
              confirmedHebrewWordIds(word).map((id) => words.get(originalSpeakerKey(id))),
            );
            if (linked) words.set(`l${word.id}`, linked);
          }
        }
      }
    }
    this.words = words;
    for (const listener of this.listeners) listener();
  }
}

/** The one speaker and colour of all; none without words or if one differs or has none. */
function same(found: readonly (WordSpeaker | undefined)[]): WordSpeaker | undefined {
  const [first] = found;
  return found.every((w) => w?.speaker.id === first?.speaker.id && w?.color === first?.color)
    ? first
    : undefined;
}

const subscribeNothing = () => () => {};

/**
 * Speaker colour of one original word, or of the original words a Septuagint word renders; the component renders again
 * only when this colour changes. Without a store there is none.
 */
export function useOriginalSpeaker(
  store: SpeakerStore | undefined,
  id: number | readonly number[],
): SpeakerColor | undefined {
  return useSyncExternalStore(store?.subscribe ?? subscribeNothing, () =>
    store?.colorOfAll((typeof id === "number" ? [id] : id).map(originalSpeakerKey)),
  );
}
