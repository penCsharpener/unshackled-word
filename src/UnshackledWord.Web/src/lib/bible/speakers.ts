import { useQuery } from "@tanstack/react-query";
import { bibleApi } from "./api";
import { assignSpeakerColors, type SpeakerColor } from "./speakerColors";
import type {
  ChapterRef,
  GetSpeakerChapterResponse,
  Speaker,
  SpeakerRange,
  VerseWords,
} from "./types";
import { wordKey } from "./words";

export const speakerKeys = {
  chapter: (bookId: number, chapter: number, level: number) =>
    ["speakers", "chapter", bookId, chapter, level] as const,
};

/** Who speaks in the chapter; asked for only while `enabled`, i.e. while the speaker colours are on. */
export function useChapterSpeakers(ref: ChapterRef | null, level: number, enabled: boolean) {
  const bookId = ref?.bookId ?? 0;
  const chapter = ref?.chapter ?? 0;
  return useQuery({
    queryKey: speakerKeys.chapter(bookId, chapter, level),
    queryFn: ({ signal }) => bibleApi.speakerChapter(bookId, chapter, level, signal),
    staleTime: Number.POSITIVE_INFINITY,
    enabled: enabled && ref !== null,
  });
}

/** Colours of the chapter: every speaker with a range, in German or original words, takes part. */
export function chapterSpeakerColors(
  data: GetSpeakerChapterResponse,
): ReadonlyMap<number, SpeakerColor> {
  const speaking = new Set([...data.german, ...data.original].map((r) => r.speakerId));
  return assignSpeakerColors(data.speakers.filter((s) => speaking.has(s.id)));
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
}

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
    return [{ key: s.key, name: language.startsWith("de") ? s.nameDe : s.nameEn, color }];
  });
}

interface WordSpeaker {
  speaker: Speaker;
  color: SpeakerColor;
}

/**
 * Speaker of every shown word, kept outside React like the `WordSelectionStore`: each word subscribes to its own colour,
 * so arriving data renders only the words that get a speaker.
 */
export class SpeakerStore {
  private words: ReadonlyMap<string, WordSpeaker> = new Map();
  private verses: readonly VerseWords[] | undefined;
  private data: GetSpeakerChapterResponse | undefined;
  private listeners = new Set<() => void>();

  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => {
      this.listeners.delete(listener);
    };
  };

  colorOf = (key: string): SpeakerColor | undefined => this.words.get(key)?.color;
  speakerOf = (key: string): Speaker | undefined => this.words.get(key)?.speaker;

  /** The shown words and the speakers of their chapter (none while they are not loaded). */
  set(verses: readonly VerseWords[], data: GetSpeakerChapterResponse | undefined): void {
    if (verses === this.verses && data === this.data) return;
    this.verses = verses;
    this.data = data;
    const words = new Map<string, WordSpeaker>();
    if (data) {
      const colors = chapterSpeakerColors(data);
      const speakers = new Map(data.speakers.map((s) => [s.id, s]));
      const ranges = new Map<number, SpeakerRange[]>();
      for (const range of data.german) {
        const list = ranges.get(range.verse);
        if (list) list.push(range);
        else ranges.set(range.verse, [range]);
      }
      for (const { verse, words: tokens } of verses) {
        const inVerse = ranges.get(verse);
        if (!inVerse) continue;
        for (const word of tokens) {
          const position = word.position;
          if (position === undefined) continue;
          const range = inVerse.find((r) => r.from <= position && position <= r.to);
          const speaker = range && speakers.get(range.speakerId);
          const color = range && colors.get(range.speakerId);
          if (speaker && color) words.set(wordKey(word), { speaker, color });
        }
      }
    }
    this.words = words;
    for (const listener of this.listeners) listener();
  }
}
