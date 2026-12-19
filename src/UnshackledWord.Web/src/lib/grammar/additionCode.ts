/**
 * Codes of added forms (roadmap 0037.6bf): the Robinson code of a Greek verb form (`V-PAI-1P`) or the root segment of a
 * Hebrew/Aramaic one (`Vqp3ms`), built from key letters, parsed back, labelled in German, and derived from a table cell.
 * The server decodes and checks every code again; this only keeps obvious mistakes out of the request.
 */

/** Letters of one key, each with the label key of `bible.grammar.<kind>.<key>`. */
export interface CodeField {
  name: string;
  kind: string;
  /** letter -> label key */
  values: Record<string, string>;
}

/** The chosen letter per field name. */
export type CodeParts = Record<string, string | undefined>;

export const GREEK_FIELDS = {
  tense: {
    name: "tense",
    kind: "tense",
    values: {
      P: "present",
      I: "imperfect",
      F: "future",
      A: "aorist",
      R: "perfect",
      L: "pluperfect",
    },
  },
  voice: {
    name: "voice",
    kind: "voice",
    values: { A: "active", M: "middle", P: "passive" },
  },
  mood: {
    name: "mood",
    kind: "mood",
    values: {
      I: "indicative",
      S: "subjunctive",
      O: "optative",
      M: "imperative",
      N: "infinitive",
      P: "participle",
    },
  },
  person: {
    name: "person",
    kind: "person",
    values: { "1": "first", "2": "second", "3": "third" },
  },
  number: { name: "number", kind: "number", values: { S: "singular", P: "plural" } },
  case: {
    name: "case",
    kind: "case",
    values: {
      N: "nominative",
      G: "genitive",
      D: "dative",
      A: "accusative",
      V: "vocative",
    },
  },
  gender: {
    name: "gender",
    kind: "gender",
    values: { M: "masculine", F: "feminine", N: "neuter" },
  },
} satisfies Record<string, CodeField>;

export const HEBREW_FIELDS = {
  stem: {
    name: "stem",
    kind: "stem",
    values: {
      q: "qal",
      N: "niphal",
      p: "piel",
      P: "pual",
      h: "hiphil",
      H: "hophal",
      t: "hithpael",
    },
  },
  form: {
    name: "form",
    kind: "hebrewForm",
    values: {
      p: "perfect",
      i: "imperfect",
      w: "sequentialImperfect",
      q: "sequentialPerfect",
      h: "cohortative",
      j: "jussive",
      v: "imperative",
      c: "infinitiveConstruct",
      a: "infinitiveAbsolute",
      r: "participleActive",
      s: "participlePassive",
    },
  },
  person: { name: "person", kind: "person", values: { "1": "first", "2": "second", "3": "third" } },
  gender: {
    name: "gender",
    kind: "gender",
    values: { m: "masculine", f: "feminine", c: "common" },
  },
  number: { name: "number", kind: "number", values: { s: "singular", p: "plural" } },
} satisfies Record<string, CodeField>;

const GREEK_CODE = /^V-([PIFARL])([AMP])(?:([ISOM])-([123])([SP])|(N)|(P)-([NGDAV])([SP])([MFN]))$/;
const HEBREW_CODE =
  /^V([qNpPhHt])(?:([piwqhjv])([123])([mfc])([sp])|([ca])\6?|([rs])([mf])([sp])[ac])$/;

/** True when the code has the shape of a verb form of the language (the server decides whether it fits the lemma). */
export function isCodeShape(code: string, hebrew: boolean): boolean {
  return parseCode(code, hebrew) !== null;
}

/** The letters of a code, or null when it is not a complete verb form code that makes sense. */
export function parseCode(code: string, hebrew: boolean): CodeParts | null {
  if (hebrew) {
    const m = HEBREW_CODE.exec(code);
    if (!m) return null;
    if (m[2]) {
      if (m[2] === "v" && m[3] !== "2") return null;
      return { stem: m[1], form: m[2], person: m[3], gender: m[4], number: m[5] };
    }
    if (m[6]) return { stem: m[1], form: m[6] };
    return { stem: m[1], form: m[7], gender: m[8], number: m[9] };
  }
  const m = GREEK_CODE.exec(code);
  if (!m) return null;
  const base = { tense: m[1], voice: m[2] };
  if (m[3]) {
    if (m[3] === "M" && m[4] === "1") return null;
    return { ...base, mood: m[3], person: m[4], number: m[5] };
  }
  if (m[6]) return { ...base, mood: "N" };
  return { ...base, mood: "P", case: m[8], number: m[9], gender: m[10] };
}

/** Fields shown for the chosen letters, in order: the later fields depend on mood (Greek) or form (Hebrew). */
export function codeFields(parts: CodeParts, hebrew: boolean): CodeField[] {
  if (hebrew) {
    const form = parts.form;
    const base = [HEBREW_FIELDS.stem, HEBREW_FIELDS.form];
    if (!form || form === "c" || form === "a") return base;
    if (form === "r" || form === "s") return [...base, HEBREW_FIELDS.gender, HEBREW_FIELDS.number];
    return [...base, HEBREW_FIELDS.person, HEBREW_FIELDS.gender, HEBREW_FIELDS.number];
  }
  const base = [GREEK_FIELDS.tense, GREEK_FIELDS.voice, GREEK_FIELDS.mood];
  const mood = parts.mood;
  if (mood === "N" || !mood) return base;
  if (mood === "P") return [...base, GREEK_FIELDS.case, GREEK_FIELDS.number, GREEK_FIELDS.gender];
  return [...base, GREEK_FIELDS.person, GREEK_FIELDS.number];
}

/** The code of complete parts, or null while a field is missing. */
export function buildCode(parts: CodeParts, hebrew: boolean): string | null {
  const need = codeFields(parts, hebrew).map((field) => parts[field.name]);
  if (need.some((value) => !value)) return null;
  const code = hebrew ? buildHebrew(parts) : buildGreek(parts);
  return code && isCodeShape(code, hebrew) ? code : null;
}

function buildGreek(p: CodeParts): string {
  const head = `V-${p.tense}${p.voice}${p.mood}`;
  if (p.mood === "N") return head;
  if (p.mood === "P") return `${head}-${p.case}${p.number}${p.gender}`;
  return `${head}-${p.person}${p.number}`;
}

function buildHebrew(p: CodeParts): string {
  const head = `V${p.stem}${p.form}`;
  if (p.form === "c" || p.form === "a") return `${head}${p.form}`;
  if (p.form === "r" || p.form === "s") return `${head}${p.gender}${p.number}a`;
  return `${head}${p.person}${p.gender}${p.number}`;
}

const letterOf = (field: CodeField, key: string | undefined) =>
  Object.entries(field.values).find(([, value]) => value === key)?.[0];

const HEBREW_STEM_ID = new Map(Object.entries(HEBREW_FIELDS.stem.values).map(([l, k]) => [k, l]));

/**
 * The code a table cell stands for (the fixed code of its "+"), from the table id, row key and column key of the layout;
 * null for cells that are not one verb form (nominal and suffixed tables, deponent voices).
 */
export function cellCode(
  tableId: string,
  rowKey: string,
  columnKey: string,
  hebrew: boolean,
): string | null {
  const [section, a, b] = tableId.split(".");
  const [r1, r2] = rowKey.split(".");
  const [c1, c2] = columnKey.split(".");
  if (hebrew) {
    const stem = a ? HEBREW_STEM_ID.get(a) : undefined;
    if (!stem) return null;
    const formLetter = (key: string) => letterOf(HEBREW_FIELDS.form, key);
    if (section === "finite") {
      const form = formLetter(columnKey);
      if (!form || !"piwqhjv".includes(form) || !/^[123][mfc][sp]$/.test(rowKey)) return null;
      return finish({ stem, form, person: rowKey[0], gender: rowKey[1], number: rowKey[2] }, true);
    }
    if (section === "infinitive") {
      const form = formLetter(rowKey);
      return form === "c" || form === "a" ? finish({ stem, form }, true) : null;
    }
    if (section === "participle") {
      const form = formLetter(rowKey);
      if ((form !== "r" && form !== "s") || !/^[mf][sp]$/.test(columnKey)) return null;
      return finish({ stem, form, gender: columnKey[0], number: columnKey[1] }, true);
    }
    return null;
  }
  const g = GREEK_FIELDS;
  const letter = (name: keyof typeof GREEK_FIELDS, key: string | undefined) =>
    letterOf(g[name], key);
  if (section === "finite") {
    return finish(
      {
        tense: letter("tense", columnKey) ?? "",
        voice: letter("voice", b) ?? "",
        mood: letter("mood", a) ?? "",
        person: letter("person", r1) ?? "",
        number: letter("number", r2) ?? "",
      },
      false,
    );
  }
  if (section === "imperative") {
    return finish(
      {
        tense: letter("tense", columnKey) ?? "",
        voice: letter("voice", a) ?? "",
        mood: "M",
        person: letter("person", r1) ?? "",
        number: letter("number", r2) ?? "",
      },
      false,
    );
  }
  if (section === "infinitive") {
    return finish(
      { tense: letter("tense", columnKey) ?? "", voice: letter("voice", rowKey) ?? "", mood: "N" },
      false,
    );
  }
  if (section === "participle") {
    return finish(
      {
        tense: letter("tense", a) ?? "",
        voice: letter("voice", b) ?? "",
        mood: "P",
        case: letter("case", rowKey) ?? "",
        number: letter("number", c1) ?? "",
        gender: letter("gender", c2) ?? "",
      },
      false,
    );
  }
  return null;
}

function finish(parts: CodeParts, hebrew: boolean): string | null {
  return buildCode(parts, hebrew);
}

/** Letters a form must consist of (the server checks again): Greek with accents, Hebrew with points. */
export const lettersOf = (hebrew: boolean) =>
  hebrew ? /^[\p{Script=Hebrew}\p{M}]+$/u : /^[\p{Script=Greek}\p{M}’ʼ]+$/u;
