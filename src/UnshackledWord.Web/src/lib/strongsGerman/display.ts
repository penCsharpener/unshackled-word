import type { StrongsText } from "@/lib/bible/types";
import type { StrongsGermanRow, StrongsGermanState } from "./api";

/** A German text as shown: text (absent when only "a proposal waits" is known), source and whether the English changed since. */
export interface GermanShown {
  text?: string;
  source?: "ai" | "human";
  outdated: boolean;
}

/** What one text block shows (display rule of roadmap 0036). */
export interface StrongsTextView {
  english?: string;
  englishTruncated: boolean;
  /** Approved German: shown alone (without English) unless a proposal is shown too. */
  approved?: GermanShown;
  /** Unapproved AI text, maintainers only: shown with the English and marked. */
  proposed?: GermanShown;
  /** Show the English: there is no approved German, or a proposal is compared with it. */
  showEnglish: boolean;
}

function fromRow(row: StrongsGermanRow | undefined): GermanShown | undefined {
  return row ? { text: row.text, source: row.source, outdated: row.outdated } : undefined;
}

/**
 * Applies the display rule to the summary text, or to the state an action returned (it wins): approved German = German only;
 * a proposal = English and German (maintainers only; readers never see one, even if sent); no German = English only.
 */
export function strongsTextView(
  text: StrongsText | undefined,
  state: StrongsGermanState | null,
  maintainer: boolean,
): StrongsTextView {
  let approved: GermanShown | undefined;
  let proposed: GermanShown | undefined;
  if (state && maintainer) {
    approved = fromRow(state.approved);
    proposed = fromRow(state.proposed);
  } else if (text?.german && text.germanStatus === "approved") {
    approved = {
      text: text.german,
      source: text.germanSource,
      outdated: text.germanOutdated === true,
    };
    if (text.proposalPending && maintainer)
      proposed = { text: text.proposedGerman, outdated: false, source: "ai" };
  } else if (maintainer && text?.german && text.germanStatus === "proposed") {
    proposed = {
      text: text.german,
      source: text.germanSource,
      outdated: text.germanOutdated === true,
    };
  }
  const english = text?.english?.trim() ? text.english : undefined;
  return {
    english,
    englishTruncated: text?.englishTruncated === true,
    approved,
    proposed,
    showEnglish: english !== undefined && (approved === undefined || proposed !== undefined),
  };
}
