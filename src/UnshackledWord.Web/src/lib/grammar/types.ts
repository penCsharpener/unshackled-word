/** Contracts of `api/grammar/*` (roadmap 0037.2). */

export type GrammarLanguageFilter = "all" | "grc" | "hbo" | "arc";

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

/** One form in a paradigm cell (roadmap 0037.3). */
export interface GrammarCellForm {
  code: string;
  form: string;
  formKey: string;
  spellings: string[];
  occurrences: number;
  /** `both`: an NT and an LXX form of the same spelling merged into one chip (client side only). */
  corpus: "nt" | "ot" | "lxx" | "added" | "both";
  status: "confirmed" | "proposed";
  /** Hebrew/Aramaic state marker (`absolute`, `construct`, `determined`). */
  state?: string;
  /** Hebrew pronominal suffix (`3ms`); with code and form key the identity of a suffixed form. */
  suffix?: string;
  /** Strong's variant (`H6965I`); the variant chips filter on it. */
  strongs?: string;
  /** German gloss ("er/sie/es löste", roadmap 0037.8); only confirmed ones for readers, proposals for maintainers. */
  gloss?: string;
  glossStatus?: "confirmed" | "proposed";
}

export interface GrammarCell {
  columnKey: string;
  forms: GrammarCellForm[];
}

/** A paradigm row; `labelKeys` are language-neutral keys (`person.second`, `number.singular`, `case.genitive`, …). */
export interface GrammarTableRow {
  rowKey: string;
  labelKeys: string[];
  cells: GrammarCell[];
}

export interface GrammarColumn {
  key: string;
  labelKey: string;
}

export interface GrammarTable {
  id: string;
  titleKeys: string[];
  deponent?: boolean;
  columns: GrammarColumn[];
  rows: GrammarTableRow[];
}

export interface GrammarSection {
  id: string;
  titleKey: string;
  tables: GrammarTable[];
}

export interface GrammarLemmaResponse {
  group: GrammarLemmaGroup;
  /** Raw rows per paradigm family; their total is the count of the "Datenzeilen" switch. */
  paradigmGroups?: { paradigmGroup: string; rows: GrammarFormRow[] }[];
  sections?: GrammarSection[];
}

export interface GrammarLemmaRowsResponse {
  rows: GrammarFormRow[];
}

/** One added form (`api/maintainer/grammar-forms/additions`, roadmap 0037.6b). */
export interface GrammarAddition {
  id: number;
  lemmaKey: string;
  strongs: string;
  code: string;
  suffix?: string;
  form: string;
  formKey: string;
  source: string;
  /** `proposed` (AI, maintainers only), `confirmed` or `rejected` (roadmap 0037.10). */
  status?: "proposed" | "confirmed" | "rejected";
  /** `ai` (form-fill run) or `human`. */
  origin?: "ai" | "human";
  updatedAt: string;
}

export type GrammarAdditionReviewAction = "confirm" | "edit" | "reject";

/** Body of `PUT api/maintainer/grammar-forms/additions/review`; null/absent fields keep the stored value. */
export interface GrammarAdditionReviewBody {
  id: number;
  action: GrammarAdditionReviewAction;
  strongs?: string;
  code?: string;
  suffix?: string;
  form?: string;
  source?: string;
}

/** Body of adding and changing an added form; `lemmaKey` is ignored when changing. */
export interface GrammarAdditionBody {
  lemmaKey: string;
  strongs?: string;
  code: string;
  suffix?: string;
  form: string;
  source?: string;
  /** Optional German gloss of the code ("er/sie/es löste"); only when adding (roadmap 0037.8). */
  gloss?: string;
}

/** Answer of the additions endpoints: the addition and the group as `GET grammar/lemmas/{lemmaKey}` returns it. */
export interface GrammarAdditionResult {
  addition: GrammarAddition;
  lemma?: GrammarLemmaResponse;
}
