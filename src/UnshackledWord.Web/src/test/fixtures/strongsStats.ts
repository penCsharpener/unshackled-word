import type {
  ComposedOfItem,
  GetStrongsSummaryResponse,
  GetWordStatsResponse,
  StrongsDictionaryTexts,
  StrongsText,
} from "@/lib/bible/types";

export const fixtureSummary: GetStrongsSummaryResponse = {
  strongs: "G26",
  language: "greek",
  lemma: "ἀγάπη",
  transliteration: "agapē",
  gloss: "love",
  occurrenceCount: 116,
  verseCount: 110,
  mappedCount: 113,
  unmappedCount: 3,
  statsRefreshing: false,
  compositionState: "unchecked",
  composedOf: [],
  byBook: [
    { bibleBookId: 40, count: 80, verseCount: 75 },
    { bibleBookId: 66, count: 36, verseCount: 35 },
  ],
  renderings: [
    { word: "Liebe", key: "liebe", count: 90 },
    { word: "Lieben", key: "lieben", count: 20 },
  ],
};

/** Snapshot mode: lemma + part of speech per rendering, the same lemma with two parts of speech. */
export const fixtureSnapshotSummary: GetStrongsSummaryResponse = {
  ...fixtureSummary,
  statsRefreshedAt: "2026-11-12T10:30:00Z",
  renderings: [
    { word: "Liebe", key: "liebe", pos: "NOUN", count: 80 },
    { word: "lieben", key: "lieben", pos: "VERB", count: 20 },
    { word: "lieben", key: "lieben", pos: "NOUN", count: 6 },
  ],
};

export const fixtureWordStats: GetWordStatsResponse = {
  word: "Liebe",
  testament: "nt",
  occurrenceCount: 100,
  verseCount: 95,
  unmappedCount: 2,
  byBook: [{ bibleBookId: 40, count: 100, verseCount: 95 }],
  originals: [
    {
      strongs: "G26",
      language: "greek",
      lemma: "ἀγάπη",
      transliteration: "agapē",
      gloss: "love",
      count: 90,
      totalCount: 116,
    },
    {
      strongs: "H160",
      language: "hebrew",
      lemma: "אַהֲבָה",
      gloss: "love",
      count: 10,
      totalCount: 30,
    },
  ],
};

/** "Gebildet aus" parts, deliberately out of position order: a hedged AI root, a stem, a prefix, a form-only part. */
export const fixtureComposedOf: ComposedOfItem[] = [
  {
    position: 4,
    kind: "derivedFrom",
    hedged: true,
    strongs: "G1085",
    lemma: "γένος",
    transliteration: "genos",
    gloss: "kind",
    occurrenceCount: 20,
    verseCount: 19,
    source: "ai",
  },
  {
    position: 3,
    kind: "stem",
    strongs: "G71",
    lemma: "ἄγω",
    transliteration: "agō",
    gloss: "to lead",
    occurrenceCount: 69,
    verseCount: 67,
    source: "text-parse",
  },
  {
    position: 2,
    kind: "prefix",
    strongs: "G1519",
    lemma: "εἰς",
    transliteration: "eis",
    gloss: "into",
    occurrenceCount: 1767,
    verseCount: 1500,
    source: "text-parse",
  },
  { position: 1, kind: "prefix", form: "ἀ-", occurrenceCount: 0, verseCount: 0, source: "human" },
];

/** Roadmap 0036: STEP lexicon text without German (English only, shortened). */
export const fixtureLexiconEnglish: StrongsText = {
  key: "H1254A",
  english:
    "1) to create, shape, form\n1a) (Qal) to shape, fashion, create (always with God as subject)",
  englishTruncated: true,
};

/** Roadmap 0036: dictionary row with an approved (outdated) derivation, a proposed definition and English-only KJV renderings. */
export const fixtureDictionaryTexts: StrongsDictionaryTexts = {
  key: "H1254",
  derivation: {
    english: "a primitive root;",
    german: "eine Grundwurzel;",
    germanStatus: "approved",
    germanSource: "ai",
    germanOutdated: true,
  },
  strongsDef: {
    english:
      "(absolutely) to create; (qualified) to cut down (a wood), select, feed (as formative processes)",
    german: "(absolut) erschaffen; (eingeschränkt) abholzen (einen Wald), auswählen, nähren",
    germanStatus: "proposed",
    germanSource: "ai",
  },
  kjvDef: { english: "choose, create (creator), cut down, dispatch, do, make (fat)" },
};

/** Roadmap 0036: summary of H1254 with both text parts (maintainer view: one proposal). */
export const fixtureSummaryWithTexts: GetStrongsSummaryResponse = {
  ...fixtureSummary,
  strongs: "H1254",
  language: "hebrew",
  lemma: "בָּרָא",
  lexiconText: fixtureLexiconEnglish,
  dictionary: fixtureDictionaryTexts,
};
