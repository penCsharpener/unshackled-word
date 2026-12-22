import type { ReactNode } from "react";
import type { ReaderSide } from "@/lib/bible/readerLayout";

export interface VerseSidePanelProps {
  /** `tsk`, `original`, `syntax` (roadmap 0033.5f), `lxx` (roadmap 0028.4f) or `similar`; names the tool of the group (`data-mode`). */
  mode: "tsk" | "original" | "syntax" | "lxx" | "similar";
  /** accessible name, e.g. "Querverweise zu Vers 16" */
  label: string;
  /** Side column it stands in; default the left one. Without side columns it has no effect. */
  side?: ReaderSide;
  children: ReactNode;
}

/**
 * Study data of one verse. With side columns it stands in the row of its verse (`.verse-side` in `index.css`), which is as
 * tall as the taller of the two, so every cross reference and the whole original text stay visible; without them it
 * stands under the verse.
 */
export function VerseSidePanel({ mode, label, side, children }: VerseSidePanelProps) {
  return (
    // biome-ignore lint/a11y/useSemanticElements: a labelled group of links, not a form fieldset
    <div
      role="group"
      aria-label={label}
      data-mode={mode}
      data-side={side}
      className="verse-side font-sans"
    >
      {children}
    </div>
  );
}
