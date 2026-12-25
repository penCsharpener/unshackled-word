import { memo, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { VerseSidePanel } from "@/components/VerseSidePanel";
import type { ReaderSide } from "@/lib/bible/readerLayout";
import type { BibleStructureBook, CrossReference } from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import { useTskFlash } from "./useTskFlash";
import { shownReferences, type TskTools, VerseReferences } from "./VerseReferences";

export interface VerseRefsRowProps {
  verse: number;
  bookId: number;
  chapter: number;
  level: number;
  /** Side column the row stands in; without side columns it stands under the verse. */
  side?: ReaderSide;
  books?: BibleStructureBook[];
  words: WordSelectionStore;
  /** All references of the chapter; the switches of `tsk` filter them. */
  referencesByVerse: ReadonlyMap<number, CrossReference[]>;
  tsk: TskTools;
  /** Link mode: selected keys of this verse (absent = none). */
  linkKeys?: readonly string[];
  /** See `useTskFlash`; stable. */
  owns?: (key: string) => boolean;
}

/**
 * All cross references of one verse in the row of that verse, as links only; hover or focus shows the text of the passage.
 * Memoised, and a hovered word re-renders only the row of its verse.
 */
export const VerseRefsRow = memo(function VerseRefsRow({
  verse,
  bookId,
  chapter,
  level,
  side,
  books,
  words,
  referencesByVerse,
  tsk,
  linkKeys,
  owns,
}: VerseRefsRowProps) {
  const { t } = useTranslation();
  const all = referencesByVerse.get(verse);
  const references = useMemo(() => shownReferences(all, tsk), [all, tsk]);
  const preview = useMemo(
    () => ({ bookId, chapter, verse, level }),
    [bookId, chapter, verse, level],
  );
  const linkSelected = useMemo(() => new Set(linkKeys), [linkKeys]);
  const flash = useTskFlash({
    words,
    bookId,
    chapter,
    level,
    enabled: true,
    verse,
    referencesByVerse,
    owns,
  });
  if (references.length === 0 && !tsk.editable) return null;
  return (
    <VerseSidePanel mode="tsk" side={side} label={t("bible.sidePanel.verseTsk", { verse })}>
      <VerseReferences
        variant="inline"
        verse={verse}
        references={references}
        books={books}
        preview={preview}
        tools={tsk}
        linkSelected={linkSelected}
        flashKeys={flash?.keys}
      />
    </VerseSidePanel>
  );
});
