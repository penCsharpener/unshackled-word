import type { TFunction } from "i18next";
import type { Morphology } from "./types";

/** Order in which parts are shown. */
export const MORPHOLOGY_PART_ORDER = [
  "partOfSpeech",
  "stem",
  "hebrewForm",
  "tense",
  "voice",
  "mood",
  "person",
  "case",
  "number",
  "gender",
  "state",
  "degree",
] as const;

function morphologyParts(
  morphology: Morphology,
  t: TFunction,
  order: readonly (typeof MORPHOLOGY_PART_ORDER)[number][],
): string {
  return order
    .filter((part) => morphology[part])
    .map((part) => t(`bible.grammar.${part}.${morphology[part]}`))
    .join(" · ");
}

/** "Substantiv · Nominativ · Singular · maskulin"; falls back to `description`, then to the code. */
export function formatMorphology(morphology: Morphology, t: TFunction): string {
  return (
    morphologyParts(morphology, t, MORPHOLOGY_PART_ORDER) ||
    (morphology.description ?? morphology.code)
  );
}

/** The same in two pieces, "Verb" and "Qal · Perfekt · 3. Person"; without a known part of speech all of it is the form. */
export function splitMorphology(
  morphology: Morphology,
  t: TFunction,
): { partOfSpeech?: string; form: string } {
  if (!morphology.partOfSpeech) return { form: formatMorphology(morphology, t) };
  return {
    partOfSpeech: morphologyParts(morphology, t, ["partOfSpeech"]),
    form: morphologyParts(morphology, t, MORPHOLOGY_PART_ORDER.slice(1)),
  };
}
