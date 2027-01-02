import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { VerseSidePanel } from "@/components/VerseSidePanel";
import { bookAbbreviation, bookName } from "@/lib/bible/books";
import type { PassageTool } from "@/lib/bible/readerLayout";
import type { BibleStructureBook, CrossReference, VerseSimilarVerses } from "@/lib/bible/types";
import { shownReferences, type TskTools } from "./VerseReferences";

/** References shown as links before the count. */
export const COMPACT_REFERENCES = 5;

interface Target {
  key: string;
  bookId: number;
  chapter: number;
  verse: number;
  endVerse?: number;
}

export interface VerseRefsCompactProps {
  tool: PassageTool;
  verse: number;
  books?: BibleStructureBook[];
  /** `tsk`: all references of the verse (absent = none); the switches of `tsk` filter them. */
  references?: CrossReference[];
  tsk: TskTools;
  /** `similar`: the verse with its hits (absent = none). */
  similar?: VerseSimilarVerses;
  /** A tap on a link or the count: makes the verse the active one and opens the study sheet on the tool. Stable. */
  onOpen: (tool: PassageTool, verse: number) => void;
}

/**
 * Verweise or Ähnlich of one verse under it: the first five as short links ("Phil 3,20") and the count of the rest
 * ("+37"). Any of them opens the full texts in the study sheet, which loads them for that verse only.
 */
export const VerseRefsCompact = memo(function VerseRefsCompact({
  tool,
  verse,
  books,
  references,
  tsk,
  similar,
  onOpen,
}: VerseRefsCompactProps) {
  const { t, i18n } = useTranslation();
  const targets: Target[] =
    tool === "tsk"
      ? shownReferences(references, tsk).map((r) => ({
          key: `${r.bibleBookId}-${r.chapter}-${r.verse}-${r.endVerse ?? 0}`,
          bookId: r.bibleBookId,
          chapter: r.chapter,
          verse: r.verse,
          endVerse: r.endVerse,
        }))
      : (similar?.hits ?? []).map((h) => ({
          key: String(h.hebRefId),
          bookId: h.bibleBookId,
          chapter: h.chapter,
          verse: h.verse,
        }));
  if (targets.length === 0) return null;
  const shown = targets.slice(0, COMPACT_REFERENCES);
  const more = targets.length - shown.length;
  const label = (target: Target, full: boolean) => {
    const book = books?.find((b) => b.id === target.bookId);
    const name = book
      ? full
        ? bookName(book, i18n.language)
        : bookAbbreviation(book, i18n.language)
      : target.bookId;
    const verses = target.endVerse ? `${target.verse}–${target.endVerse}` : target.verse;
    return `${name} ${target.chapter},${verses}`;
  };
  const action = t(tool === "tsk" ? "bible.inline.openReferences" : "bible.inline.openSimilar", {
    verse,
  });
  return (
    <VerseSidePanel
      mode={tool}
      label={t(tool === "tsk" ? "bible.sidePanel.verseTsk" : "bible.sidePanel.verseSimilar", {
        verse,
      })}
    >
      <div className="flex flex-wrap items-center gap-x-3 text-sm">
        {shown.map((target) => (
          <Button
            key={target.key}
            variant="inline"
            className="min-h-8 text-accent"
            aria-label={`${label(target, true)}. ${action}`}
            onClick={() => onOpen(tool, verse)}
          >
            {label(target, false)}
          </Button>
        ))}
        {more > 0 && (
          <Button
            variant="inline"
            className="min-h-8 text-accent"
            aria-label={t("bible.inline.more", { count: more, verse })}
            onClick={() => onOpen(tool, verse)}
          >
            {`+${more}`}
          </Button>
        )}
      </div>
    </VerseSidePanel>
  );
});
