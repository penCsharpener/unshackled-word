import { hasLxx, type LxxForm, lxxOriginalWords, unitsOfForm } from "@/lib/bible/lxx";
import type {
  ChapterWord,
  GetChapterOriginalsResponse,
  GetLxxChapterResponse,
  VerseMappingOriginalWord,
} from "@/lib/bible/types";
import { groupWordsByVerse, wordKey } from "@/lib/bible/words";
import { normalizeStrongsKey } from "@/lib/composition/review";

/** The text of a chapter whose words are clicked into a colour rule. */
export type ChapterText = "german" | "original" | "lxx";

export interface KeyWord {
  id: string;
  text: string;
  /** Strong's numbers of the source words behind it, as a rule names them; empty: it cannot be added. */
  keys: readonly string[];
}
export interface KeyVerse {
  verse: number;
  words: KeyWord[];
}

/** The texts a book has: the Septuagint only for the Old Testament. */
export const chapterTexts = (bookId: number): ChapterText[] =>
  hasLxx(bookId) ? ["german", "original", "lxx"] : ["german", "original"];

/** `H0853_B` → `H0853`, `H5104G, H6578` → both, `H9009/{H4397H}` → `H4397H` (like `ColorRuleMatcher.Roots`). */
export function rootKeys(strongs: string | undefined): string[] {
  if (!strongs) return [];
  const parts = strongs.includes("{")
    ? [...strongs.matchAll(/\{([^}]*)\}/g)].map((match) => match[1] ?? "")
    : strongs.split(",");
  return parts.flatMap(
    (part) => normalizeStrongsKey(part.split("_")[0] ?? "")?.toUpperCase() ?? [],
  );
}

/** A rule key without a letter matches all letters (like `ColorRuleMatcher.KeyMatches`). */
const keyMatches = (ruleKey: string, key: string) =>
  ruleKey === key || (/\d$/.test(ruleKey) && /[A-Z]$/.test(key) && key.slice(0, -1) === ruleKey);

/** Whether the rule names every number of the word. */
export const isInRule = (ruleKeys: readonly string[], keys: readonly string[]): boolean =>
  keys.length > 0 && keys.every((key) => ruleKeys.some((ruleKey) => keyMatches(ruleKey, key)));

/** Adds the numbers of a word that the rule lacks; takes them out when it names them all. */
export const toggleKeys = (ruleKeys: string[], keys: readonly string[]): string[] =>
  isInRule(ruleKeys, keys)
    ? ruleKeys.filter((ruleKey) => !keys.some((key) => keyMatches(ruleKey, key)))
    : [...ruleKeys, ...keys.filter((key) => !isInRule(ruleKeys, [key]))];

/** Noun, verb, adjective or adverb: Greek `N-NSM`, `ADV`; Hebrew `HR/Ncfsa` (language letter, then the parts). */
const isContentCode = (strongs: string, code: string) =>
  strongs.startsWith("G")
    ? /^(N|V|A|ADV)(-|$)/.test(code)
    : code
        .slice(1)
        .split("/")
        .some((part) => /^[NVAD]/.test(part));

/**
 * The numbers of a German word. Mostly it stands for one source word; of several, articles, pronouns, prepositions,
 * conjunctions and particles are left out, unless there is nothing else.
 */
function germanKeys(rows: readonly ChapterWord[]): string[] {
  const linked = rows.filter((row) => row.strongs);
  const content = linked.filter((row) =>
    isContentCode(row.strongs ?? "", row.grammaticalKey ?? ""),
  );
  return [
    ...new Set((content.length > 0 ? content : linked).flatMap((row) => rootKeys(row.strongs))),
  ];
}

export function germanKeyVerses(rows: readonly ChapterWord[]): KeyVerse[] {
  const rowsOf = new Map<string, ChapterWord[]>();
  for (const row of rows) {
    const id = wordKey(row);
    const known = rowsOf.get(id);
    if (known) known.push(row);
    else rowsOf.set(id, [row]);
  }
  return groupWordsByVerse([...rows]).map(({ verse, words }) => ({
    verse,
    words: words.map((word) => {
      const id = wordKey(word);
      return { id, text: word.text, keys: germanKeys(rowsOf.get(id) ?? []) };
    }),
  }));
}

const sourceWords = (words: readonly VerseMappingOriginalWord[]): KeyWord[] =>
  words.map((word) => ({
    id: String(word.id),
    text: word.original,
    keys: rootKeys(word.strongs),
  }));

export const originalKeyVerses = (response: GetChapterOriginalsResponse): KeyVerse[] =>
  response.verses.map(({ verse, words }) => ({ verse, words: sourceWords(words) }));

/** `form`: the text form of Daniel. */
export const lxxKeyVerses = (response: GetLxxChapterResponse, form: LxxForm): KeyVerse[] =>
  response.verses.map(({ verse, units }) => ({
    verse,
    words: sourceWords(lxxOriginalWords(unitsOfForm(units, form))),
  }));
