import type { CompositionKind } from "@/lib/bible/types";
import type {
  CompositionLanguage,
  CompositionOutcome,
  CompositionPartInput,
  CompositionSet,
  CompositionSource,
  SaveCompositionBody,
} from "./reviewApi";

// Pure helpers of the composition editor and review (roadmap 0034.13f): kinds per language, the closed prefix
// table, the editor draft and a mirror of the server rules the editor can check before saving (the server's
// `CompositionAnswerValidator` stays the authority, e.g. for the preposition table and cycles).

export const COMPOSITION_OUTCOMES: readonly CompositionOutcome[] = [
  "links",
  "primitive",
  "foreign",
  "unknown",
];

/** Kinds a part may have, by the language of the word (prefix/stem/compoundPart Greek only, root Hebrew/Aramaic only). */
export function kindsFor(language: CompositionLanguage): readonly CompositionKind[] {
  return language === "greek"
    ? ["prefix", "stem", "compoundPart", "derivedFrom", "borrowedFrom", "variantOf"]
    : ["root", "derivedFrom", "borrowedFrom", "variantOf"];
}

/** Greek prefixes without an entry: the closed form table of the server (`CompositionAnswerValidator.GreekPrefixForms`). */
export const GREEK_PREFIX_FORMS: readonly string[] = [
  "ἀ-",
  "δυσ-",
  "ἀρχι-",
  "ἡμι-",
  "νη-",
  "ἀμφί-",
];

/** A form instead of a key is allowed only for a Greek prefix and Hebrew/Aramaic root letters. */
export const formAllowed = (language: CompositionLanguage, kind: CompositionKind): boolean =>
  language === "greek" ? kind === "prefix" : kind === "root";

/** A lexicon entry as a picker shows it. */
export interface StrongsKeyValue {
  strongs: string;
  lemma?: string;
  transliteration?: string;
  gloss?: string;
}

/** One part row of the editor; `id` keeps the row identity when rows move. */
export interface DraftPart {
  id: number;
  kind: CompositionKind;
  mode: "key" | "form";
  key: StrongsKeyValue | null;
  form: string;
  hedged: boolean;
}

export interface CompositionDraft {
  outcome: CompositionOutcome;
  parts: DraftPart[];
}

let partSeq = 0;

export function newDraftPart(language: CompositionLanguage): DraftPart {
  partSeq += 1;
  return {
    id: partSeq,
    kind: language === "greek" ? "stem" : "root",
    mode: "key",
    key: null,
    form: "",
    hedged: false,
  };
}

/** The editor start: the given set (proposal or confirmed), else one empty part with outcome `links`. */
export function draftFromSet(
  set: CompositionSet | undefined,
  language: CompositionLanguage,
): CompositionDraft {
  if (!set) return { outcome: "links", parts: [newDraftPart(language)] };
  const parts: DraftPart[] = [...set.parts]
    .sort((a, b) => a.position - b.position)
    .map((p) => {
      partSeq += 1;
      return {
        id: partSeq,
        kind: p.kind,
        mode: p.key ? "key" : "form",
        key: p.key
          ? { strongs: p.key, lemma: p.lemma, transliteration: p.transliteration, gloss: p.gloss }
          : null,
        form: p.form ?? "",
        hedged: p.hedged,
      };
    });
  if (set.outcome === "links" && parts.length === 0) parts.push(newDraftPart(language));
  return { outcome: set.outcome, parts };
}

export type DraftIssueCode =
  | "noParts"
  | "keyMissing"
  | "formMissing"
  | "formNotAllowed"
  | "rootLetters"
  | "selfPart"
  | "stemCount"
  | "stemLast";

/** A problem the editor shows before saving; `part` is 1-based. */
export interface DraftIssue {
  code: DraftIssueCode;
  part?: number;
}

const HEBREW_MARKS = /[֑-ׇ]/g;
const HEBREW_BLOCK = /^[֐-׿]+$/;
const HEBREW_CONSONANT = /[א-ת]/g;

/** 2 to 4 Hebrew consonants (points and accents ignored), nothing outside the Hebrew block. */
export function isHebrewRootLetters(form: string): boolean {
  const trimmed = form.trim();
  if (!HEBREW_BLOCK.test(trimmed)) return false;
  const letters = trimmed.replace(HEBREW_MARKS, "").match(HEBREW_CONSONANT) ?? [];
  return letters.length >= 2 && letters.length <= 4;
}

/** The rules of the server the editor can check without a lookup; empty when the draft may be saved. */
export function validateDraft(
  draft: CompositionDraft,
  strongs: string,
  language: CompositionLanguage,
): DraftIssue[] {
  if (draft.outcome !== "links") return [];
  if (draft.parts.length === 0) return [{ code: "noParts" }];
  const issues: DraftIssue[] = [];
  draft.parts.forEach((p, i) => {
    const part = i + 1;
    if (p.mode === "key") {
      if (!p.key) issues.push({ code: "keyMissing", part });
      else if (p.key.strongs === strongs) issues.push({ code: "selfPart", part });
    } else if (!formAllowed(language, p.kind)) {
      issues.push({ code: "formNotAllowed", part });
    } else if (!p.form.trim()) {
      issues.push({ code: "formMissing", part });
    } else if (language !== "greek" && !isHebrewRootLetters(p.form)) {
      issues.push({ code: "rootLetters", part });
    }
  });
  const stems = draft.parts.flatMap((p, i) => (p.kind === "stem" ? [i] : []));
  if (stems.length > 1) issues.push({ code: "stemCount" });
  else if (stems.length === 1 && stems[0] !== draft.parts.length - 1)
    issues.push({ code: "stemLast" });
  return issues;
}

/** The `PUT` body of a draft: parts only for `links`. */
export function toSaveBody(draft: CompositionDraft): SaveCompositionBody {
  if (draft.outcome !== "links") return { outcome: draft.outcome, parts: [] };
  return {
    outcome: "links",
    parts: draft.parts.map(
      (p): CompositionPartInput =>
        p.mode === "key"
          ? { kind: p.kind, key: p.key?.strongs, hedged: p.hedged }
          : { kind: p.kind, form: p.form.trim(), hedged: p.hedged },
    ),
  };
}

/** A part as `CompositionPartList` shows it: the public summary item or a stored part of a set. */
export interface CompositionPartView {
  position: number;
  kind: CompositionKind;
  hedged?: boolean;
  strongs?: string;
  form?: string;
  lemma?: string;
  transliteration?: string;
  gloss?: string;
  /** Without counts the list shows no count line (proposals, review). */
  occurrenceCount?: number;
  verseCount?: number;
  source?: CompositionSource;
}

export const partViewsOf = (set: CompositionSet): CompositionPartView[] =>
  set.parts.map((p) => ({
    position: p.position,
    kind: p.kind,
    hedged: p.hedged,
    strongs: p.key,
    form: p.form,
    lemma: p.lemma,
    transliteration: p.transliteration,
    gloss: p.gloss,
  }));

/** Normalizes a typed Strong's key as the lexicon writes it (`g94` → `G0094`, `h1254A` → `H1254A`); null when it is none. */
export function normalizeStrongsKey(text: string): string | null {
  const match = /^\s*([GgHh])\s*0*(\d{1,5})([A-Za-z]?)\s*$/.exec(text);
  if (!match) return null;
  const [, letter = "", digits = "", extra = ""] = match;
  if (Number(digits) === 0) return null;
  return `${letter.toUpperCase()}${digits.padStart(4, "0")}${extra}`;
}
