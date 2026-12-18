/** Contracts of `api/grammar/*` (roadmap 0037.2). */

export type GrammarLanguageFilter = "all" | "grc" | "hbo";

export interface GrammarLemmaHit {
  lemmaKey: string;
  language: string;
  strongs: string;
  lemma: string;
  transliteration: string;
  gloss: string;
  glossLanguage: "de" | "en";
  partOfSpeech: string;
  count: number;
}

export interface GrammarLemmaGroup {
  lemmaKey: string;
  language: string;
  baseStrongs: string;
  variants: string[];
  lemma: string;
  transliteration: string;
  gloss: string;
  glossLanguage: "de" | "en";
  partOfSpeech: string;
  countNt: number;
  countOt: number;
  countLxxConfirmed: number;
  countLxxProposed: number;
}

/** Decoded `MorphologyKey` strings; keys that do not apply are omitted. */
export interface GrammarFormKeys {
  tense?: string;
  voice?: string;
  mood?: string;
  person?: string;
  number?: string;
  gender?: string;
  case?: string;
  degree?: string;
  stem?: string;
  hebrewForm?: string;
  state?: string;
  suffix?: string;
}

export interface GrammarFormRow {
  code: string;
  strongs: string;
  paradigmGroup: string;
  keys: GrammarFormKeys;
  form: string;
  formKey: string;
  spellings: string[];
  occurrences: number;
  corpus: "nt" | "ot" | "lxx" | "added";
  status: "confirmed" | "proposed";
}

export interface GrammarLemmaResponse {
  group: GrammarLemmaGroup;
}

export interface GrammarLemmaRowsResponse {
  rows: GrammarFormRow[];
}
