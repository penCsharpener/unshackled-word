import type { ReactNode } from "react";
import { useLightTheme } from "@/lib/bible/lightSurfaces";
import type { ReaderSide } from "@/lib/bible/readerLayout";
import { VERSE_NUMBER_CLASS, VERSE_NUMBER_GUTTER } from "@/lib/bible/verseNumberStyle";

export interface VerseSidePanelProps {
  /** `tsk`, `original`, `syntax` (roadmap 0033.5f), `lxx` (roadmap 0028.4f) or `similar`; names the tool of the group (`data-mode`). */
  mode: "tsk" | "original" | "syntax" | "lxx" | "similar";
  /** accessible name, e.g. "Querverweise zu Vers 16" */
  label: string;
  /** Side column it stands in; default the left one. Without side columns it has no effect. */
  side?: ReaderSide;
  /** Shows the verse number beside the content, as in the German text; for right-to-left text on the right. */
  verseNumber?: { verse: number; rtl?: boolean };
  children: ReactNode;
}

/**
 * Study data of one verse. With side columns it stands in the row of its verse (`.verse-side` in `index.css`), which is as
 * tall as the taller of the two, so every cross reference and the whole original text stay visible; without them it
 * stands under the verse.
 */
export function VerseSidePanel({ mode, label, side, verseNumber, children }: VerseSidePanelProps) {
  const theme = useLightTheme(mode);
  return (
    // biome-ignore lint/a11y/useSemanticElements: a labelled group of links, not a form fieldset
    <div
      role="group"
      aria-label={label}
      data-mode={mode}
      data-side={side}
      data-theme={theme}
      className="verse-side font-sans"
    >
      {verseNumber ? (
        <div className={verseNumber.rtl ? "relative pe-11" : VERSE_NUMBER_GUTTER}>
          {/* the group already names the verse; in the syntax the words stand below the room for the arcs */}
          <span
            aria-hidden="true"
            data-verse-number
            className={`${VERSE_NUMBER_CLASS} text-fg-muted ${mode === "syntax" ? "top-7" : "top-0"} ${verseNumber.rtl ? "right-0.5" : "left-0.5"}`}
          >
            {verseNumber.verse}
          </span>
          {children}
        </div>
      ) : (
        children
      )}
    </div>
  );
}
