import type { GrammarCellForm, GrammarSection } from "./types";

/** URL param of the corpus switch (`?corpus=nt|lxx`); absent means both. */
export const CORPUS_PARAM = "corpus";
/** URL param of the maintainer filter "nur vorgeschlagene" (`?proposed=1`). */
export const PROPOSED_PARAM = "proposed";

/** Textbasis of the Greek paradigm tables (roadmap 0037.6f). */
export type CorpusChoice = "nt" | "lxx" | "both";

export const CORPUS_CHOICES: CorpusChoice[] = ["nt", "lxx", "both"];

export const parseCorpus = (value: string | null): CorpusChoice =>
  value === "nt" || value === "lxx" ? value : "both";

/** What the sections hold: the switch shows only when there are LXX forms, the maintainer filter when some are proposed, "ergänzte Formen" when some are added, "Deutsch" when some have a gloss. */
export function corpusStats(sections: GrammarSection[]): {
  lxx: boolean;
  proposed: boolean;
  added: boolean;
  gloss: boolean;
} {
  let lxx = false;
  let proposed = false;
  let added = false;
  let gloss = false;
  for (const section of sections) {
    for (const table of section.tables) {
      for (const row of table.rows) {
        for (const cell of row.cells) {
          for (const form of cell.forms) {
            if (form.corpus === "lxx") lxx = true;
            if (form.status === "proposed") proposed = true;
            if (form.corpus === "added") added = true;
            if (form.gloss) gloss = true;
          }
        }
      }
    }
  }
  return { lxx, proposed, added, gloss };
}

/**
 * The predicate of the corpus switch, "nur vorgeschlagene" and "ergänzte Formen"; undefined when nothing is filtered.
 * Added forms belong to no corpus, so the corpus choice never hides them; only their own switch does. "nur vorgeschlagene" keeps the proposed additions.
 */
export function corpusFilter(
  choice: CorpusChoice,
  onlyProposed: boolean,
  showAdded = true,
): ((form: GrammarCellForm) => boolean) | undefined {
  if (choice === "both" && !onlyProposed && showAdded) return undefined;
  return (form) => {
    if (form.corpus === "added") return showAdded && (!onlyProposed || form.status === "proposed");
    if (onlyProposed && form.status !== "proposed") return false;
    if (choice === "nt") return form.corpus !== "lxx";
    if (choice === "lxx") return form.corpus === "lxx";
    return true;
  };
}
