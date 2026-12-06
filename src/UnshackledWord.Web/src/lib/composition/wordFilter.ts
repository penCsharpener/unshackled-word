import { foldGrammar } from "@/lib/search/grammarSearch";
import { normalizeStrongsKey } from "./review";

// Client-side word filter of the tab "Wortbildung" (run report, review list): finds an entry by its Greek or Hebrew word
// typed without accents or points (virtual keyboards), by transliteration, by English gloss or by Strong's key.

/** Hebrew final letters folded to their normal form, Greek final sigma to sigma. */
const FINALS: Record<string, string> = { ך: "כ", ם: "מ", ן: "נ", ף: "פ", ץ: "צ", ς: "σ" };
const FINAL_LETTERS = /[ךםןףץς]/g;
/** Maqaf, paseq, sof pasuq and the punctuation of a lexicon form (`ἀ-`, `-ον`). */
const DROPPED = /[־׀׃׳״\-–,.;·'’]/g;

/**
 * The folded form of a word for the filter: lower case, Greek accents and breathings and Hebrew points and accents
 * dropped (the same `\p{Mn}` folding as the grammar search, `foldGrammar`), final letters as normal letters, punctuation
 * dropped and white space collapsed. `ἀδικία` and `αδικια`, `בָּרָא` and `ברא` fold alike.
 */
export function foldWord(text: string): string {
  return foldGrammar(text)
    .replace(FINAL_LETTERS, (c) => FINALS[c] ?? c)
    .replace(DROPPED, "")
    .replace(/\s+/g, " ")
    .trim();
}

/** What the filter looks at; absent fields are skipped. */
export interface WordFilterFields {
  /** Strong's key, e.g. `G0619` or `H1254A`. */
  key: string;
  lemma?: string;
  transliteration?: string;
  gloss?: string;
}

export type WordMatcher = (fields: WordFilterFields) => boolean;

/**
 * A matcher for the typed filter, or null for an empty one (no filter). A typed key (`g619`, `G0619`, `H1254`) matches
 * the key and its letter variants (`G0619` finds `G0619`, `H1254` finds `H1254A`); any other text matches a part of the
 * folded word, transliteration or gloss, or of the key as written (`G06`).
 */
export function wordMatcher(query: string): WordMatcher | null {
  const folded = foldWord(query);
  if (folded === "") return null;
  const key = normalizeStrongsKey(query);
  const upper = query.trim().toUpperCase();
  return (fields) => {
    if (key && fields.key.startsWith(key)) return true;
    if (fields.key.includes(upper)) return true;
    return [fields.lemma, fields.transliteration, fields.gloss].some(
      (value) => value !== undefined && value !== "" && foldWord(value).includes(folded),
    );
  };
}
