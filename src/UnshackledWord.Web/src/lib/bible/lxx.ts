import { useQuery } from "@tanstack/react-query";
import { useSyncExternalStore } from "react";
import { bibleApi } from "./api";
import { bookAbbreviation } from "./books";
import type {
  BibleStructureBook,
  LxxElbVerse,
  LxxUnit,
  LxxWord,
  VerseMappingOriginalWord,
} from "./types";

/** Daniel's two Greek text forms: Old Greek and Theodotion (roadmap 0028). */
export type LxxForm = "og" | "th";

export const LXX_FORM_KEY = "uw.reader.lxxForm";
export const DANIEL_BOOK_ID = 27;

/** The LXX mode exists for Old Testament chapters only (Elberfelder books 1..39). */
export function hasLxx(bookId: number): boolean {
  return bookId >= 1 && bookId <= 39;
}

/** Stored Daniel text form; Theodotion when nothing (or no storage, or anything unknown) is there. */
export function readLxxForm(): LxxForm {
  try {
    return localStorage.getItem(LXX_FORM_KEY) === "og" ? "og" : "th";
  } catch {
    return "th";
  }
}

/** The choice while storage is unavailable. */
let unstored: LxxForm | undefined;
const formListeners = new Set<() => void>();
const subscribeForm = (listener: () => void) => {
  formListeners.add(listener);
  return () => {
    formListeners.delete(listener);
  };
};

function setLxxForm(next: LxxForm): void {
  try {
    localStorage.setItem(LXX_FORM_KEY, next);
    unstored = undefined;
  } catch {
    unstored = next;
  }
  for (const listener of formListeners) listener();
}

/** The reader's Daniel text form, the same for the panel and the pages of the book view and remembered in this browser. */
export function useLxxForm() {
  const form = useSyncExternalStore(subscribeForm, () => unstored ?? readLxxForm());
  return [form, setLxxForm] as const;
}

/** Units of the chosen text form; units without a form (every book but Daniel) always stay. */
export function unitsOfForm(units: readonly LxxUnit[], form: LxxForm): LxxUnit[] {
  return units.filter((u) => u.textForm === "" || u.textForm === form);
}

/** A run of the verse's units: one mapped unit, or consecutive additions shown in one frame. */
export type LxxBlock = { kind: "unit"; unit: LxxUnit } | { kind: "addition"; units: LxxUnit[] };

/** Groups consecutive additions (Est addition A has 17 units) into one block; the reading order is kept. */
export function lxxBlocks(units: readonly LxxUnit[]): LxxBlock[] {
  const blocks: LxxBlock[] = [];
  for (const unit of units) {
    const last = blocks[blocks.length - 1];
    if (unit.isAddition && last?.kind === "addition") last.units.push(unit);
    else if (unit.isAddition) blocks.push({ kind: "addition", units: [unit] });
    else blocks.push({ kind: "unit", unit });
  }
  return blocks;
}

/**
 * Rahlfs reference of a unit with the reader's book abbreviation: "Jer 32,1" (German) or "Jer 32:1" (English); a
 * subverse as ".k" like the source label (`1Ki.2:35.1`). The numeric book id is shown until the books are loaded.
 */
export function lxxReference(
  unit: Pick<LxxUnit, "bibleBookId" | "chapter" | "verse" | "subverse">,
  books: readonly BibleStructureBook[] | undefined,
  language: string,
): string {
  const book = books?.find((b) => b.id === unit.bibleBookId);
  const name = book ? bookAbbreviation(book, language) : String(unit.bibleBookId);
  const separator = language.startsWith("en") ? ":" : ",";
  const sub = unit.subverse > 0 ? `.${unit.subverse}` : "";
  return `${name} ${unit.chapter}${separator}${unit.verse}${sub}`;
}

/** Chapter and verse of a Rahlfs reference of the source without the book: `Psa.9:22` is "9,22" (German) or "9:22" (English). */
export function lxxNumber(label: string, language: string): string {
  const number = label.slice(label.indexOf(".") + 1);
  return language.startsWith("en") ? number : number.replace(":", ",");
}

/** A Rahlfs reference of the source (`Est.1:1.1`, always of the book it stands in) as `lxxReference` writes it. */
export function lxxLabel(
  label: string,
  bibleBookId: number,
  books: readonly BibleStructureBook[] | undefined,
  language: string,
): string {
  const [, chapter, verse, subverse] = /\.(\d+):(\d+)(?:\.(\d+))?$/.exec(label) ?? [];
  if (!chapter || !verse) return label;
  const unit = {
    bibleBookId,
    chapter: Number(chapter),
    verse: Number(verse),
    subverse: Number(subverse ?? 0),
  };
  return lxxReference(unit, books, language);
}

/**
 * The words of one or more units as `OriginalVerse` words, in reading order: positions run on across units, because
 * `OriginalVerse` sorts by position and each unit starts again at 1.
 */
export function lxxOriginalWords(
  units: readonly LxxUnit[],
  books?: readonly BibleStructureBook[],
  language = "de",
): VerseMappingOriginalWord[] {
  let position = 0;
  return units.flatMap((u) => {
    const ref = lxxReference(u, books, language);
    return [...u.words]
      .sort((a, b) => a.position - b.position)
      .map((w) => ({
        id: w.id,
        position: ++position,
        original: w.greek,
        // tagged (roadmap 0028.5): same fields as an NT word, so the margin card shows them alike
        ...(w.tag && {
          lemma: w.tag.lemma,
          strongs: w.tag.strongs,
          gloss: w.tag.gloss,
          morphologyCode: w.tag.morphology.code,
          morphology: w.tag.morphology,
        }),
        lxx: {
          ref,
          status: w.tag?.status,
          hebrewWordIds: confirmedHebrewWordIds(w),
          tagHebrewWordIds: taggedHebrewWordIds(w),
        },
      }));
  });
}

/**
 * The links every reader sees: a maintainer also gets the proposed ones, which give no speaker colour, so that the colour is
 * the same for everyone.
 */
export function confirmedHebrewWordIds(word: LxxWord): number[] {
  const proposed = new Set(word.proposedHebrewWordIds);
  return (word.hebrewWordIds ?? []).filter((id) => !proposed.has(id));
}

/**
 * The Hebrew words whose colour tags an LXX word takes (roadmap 0044.10): the confirmed links, without them those of
 * MACULA (only `Admin`/`Maintainer` get these). Proposed links give no tag; speaker colours never read MACULA.
 */
export function taggedHebrewWordIds(word: LxxWord): number[] {
  const confirmed = confirmedHebrewWordIds(word);
  return confirmed.length > 0 ? confirmed : (word.maculaHebrewWordIds ?? []);
}

/** All Hebrew words an LXX word is linked to for the marks: our links and those of MACULA. */
const markedHebrewWordIds = (word: LxxWord): number[] => [
  ...new Set([...(word.hebrewWordIds ?? []), ...(word.maculaHebrewWordIds ?? [])]),
];

/**
 * STEP Hebrew word ids linked to one LXX word of an Elb verse (roadmap 0028.10f), those of MACULA included (0043.5f); empty
 * when the word is unknown or has no link.
 */
export function lxxHebrewWordIds(verse: LxxElbVerse | undefined, lxxWordId: number): number[] {
  for (const unit of verse?.units ?? []) {
    const word = unit.words.find((w) => w.id === lxxWordId);
    if (word) return markedHebrewWordIds(word);
  }
  return [];
}

/**
 * The other way round (roadmap 0043.5f): Hebrew word id -> ids of the shown LXX words that render it. `undefined` when no
 * shown word has a link from MACULA: only then the reader marks LXX words and names MACULA, so who sees it is decided by the
 * server alone.
 */
export function lxxWordsOfHebrew(
  verses: readonly LxxElbVerse[],
  form: LxxForm,
): ReadonlyMap<number, readonly number[]> | undefined {
  const lxxOf = new Map<number, number[]>();
  let hasMacula = false;
  for (const word of verses.flatMap((v) => unitsOfForm(v.units, form)).flatMap((u) => u.words)) {
    hasMacula ||= word.maculaHebrewWordIds !== undefined;
    for (const id of markedHebrewWordIds(word)) {
      const same = lxxOf.get(id);
      if (same) same.push(word.id);
      else lxxOf.set(id, [word.id]);
    }
  }
  return hasMacula ? lxxOf : undefined;
}

/** One LXX word with tag and lexicon entry, fetched when its detail opens (the tag may change, so it is not kept long). */
export function useLxxWord(lxxWordId: number | undefined) {
  return useQuery({
    queryKey: ["bible", "lxxWord", lxxWordId ?? 0] as const,
    queryFn: ({ signal }) => bibleApi.lxxWord(lxxWordId ?? 0, signal),
    enabled: lxxWordId !== undefined,
    staleTime: 60_000,
  });
}
