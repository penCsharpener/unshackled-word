import { api } from "@/lib/api";

// Coverage of the word composition (roadmap 0034.14f): `GET api/maintainer/composition/status`, Admin/Maintainer only.
// Mirrors `CompositionCoverageContracts.cs`.

export type CompositionLanguage = "greek" | "hebrew" | "aramaic";

/** Confirmed and proposed check rows of one source (`text-parse`, `vocab`, `ai`, `human`). */
export interface CompositionCoverageSource {
  source: string;
  confirmed: number;
  proposed: number;
}

/**
 * The state of every lexicon entry of one language. The six state counts are disjoint and add up to `lexicon`:
 * `links + primitive + foreign + unknown + proposed + unchecked`.
 */
export interface CompositionCoverageLanguage {
  language: CompositionLanguage;
  lexicon: number;
  links: number;
  primitive: number;
  foreign: number;
  unknown: number;
  proposed: number;
  unchecked: number;
  /** All entries with an open proposal, also those that hold a confirmed check; not part of the sum. */
  openProposals: number;
  sources: CompositionCoverageSource[];
}

export interface CompositionCoverage {
  languages: CompositionCoverageLanguage[];
  /** Check keys that are not in the lexicon (listed in data quality, not counted above). */
  checkKeysOutsideLexicon: number;
}

export const compositionCoverageKey = ["maintainer", "composition", "status"] as const;

export function getCompositionCoverage(signal?: AbortSignal) {
  return api.get<CompositionCoverage>("/maintainer/composition/status", signal);
}
