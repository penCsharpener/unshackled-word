import type { ReactNode } from "react";
import { type ActiveVerseStore, useIsActiveVerse } from "@/lib/bible/activeVerse";

export interface VerseRowProps {
  store: ActiveVerseStore;
  verse: number;
  /** the verse belongs to the passage of the link (`?v=`) */
  inPassage: boolean;
  /** name of the revision, for a revised verse */
  revisedLabel?: string;
  /** `light`: the whole row is light, also the tools below the verse; beside side columns each part has its own theme. */
  theme?: "light";
  children: ReactNode;
}

/**
 * One verse of the reader with everything beside and below it. Subscribes to its own state in the active verse store and
 * writes it to `data-active`, which `index.css` and `group-data-active/verse:` follow; its children do not re-render.
 */
export function VerseRow({
  store,
  verse,
  inPassage,
  revisedLabel,
  theme,
  children,
}: VerseRowProps) {
  const active = useIsActiveVerse(store, verse);
  return (
    <div
      id={`v${verse}`}
      data-verse={verse}
      data-active={active ? "" : undefined}
      data-passage={inPassage ? "" : undefined}
      data-theme={theme}
      className={`group/verse verse-row relative mt-2 ${inPassage ? "bg-mark-passage" : ""} ${revisedLabel ? "before:absolute before:inset-y-0 before:-left-3 before:w-1 before:bg-accent" : ""}`}
      {...(revisedLabel && { role: "group", title: revisedLabel, "aria-label": revisedLabel })}
    >
      {children}
    </div>
  );
}
