import { memo, use, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { VerseSidePanel } from "@/components/VerseSidePanel";
import { type ActiveVerseStore, useIsActiveVerse } from "@/lib/bible/activeVerse";
import { bookAbbreviation, bookName } from "@/lib/bible/books";
import type { PaneTool } from "@/lib/bible/readerLayout";
import type { BibleStructureBook, CrossReference, VerseSimilarVerses } from "@/lib/bible/types";
import { StudyToolContext } from "./StudyToolContext";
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
  tool: PaneTool;
  verse: number;
  books?: BibleStructureBook[];
  activeVerse: ActiveVerseStore;
  /** `tsk`: all references of the verse (absent = none); the switches of `tsk` filter them. */
  references?: CrossReference[];
  tsk: TskTools;
  /** `similar`: the verse with its hits (absent = none). */
  similar?: VerseSimilarVerses;
  /**
   * A tap on a link or the count: makes the verse the active one and, below 64rem, opens the study sheet on the tool.
   * Stable.
   */
  onOpen: (tool: PaneTool, verse: number) => void;
  /**
   * Where there is no sheet (64rem to 80rem): the tap also opens the full texts under the verse, for as long as it is the
   * active one.
   */
  inPlace: boolean;
}

/**
 * Verweise or Ähnlich of one verse under it: the first five as short links ("Phil 3,20") and the count of the rest
 * ("+37"). Any of them opens the full texts, which are loaded for that verse only: in the sheet, or here under the verse.
 */
export const VerseRefsCompact = memo(function VerseRefsCompact({
  tool,
  verse,
  books,
  activeVerse,
  references,
  tsk,
  similar,
  onOpen,
  inPlace,
}: VerseRefsCompactProps) {
  const { t, i18n } = useTranslation();
  const active = useIsActiveVerse(activeVerse, verse);
  const [open, setOpen] = useState(false);
  // another active verse closes the texts for good: choosing this verse again (by a word) does not bring them back
  if (open && !active) setOpen(false);
  const expanded = inPlace && open && active;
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
  const press = () => {
    if (expanded) {
      setOpen(false);
      return;
    }
    onOpen(tool, verse);
    setOpen(true);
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
            aria-expanded={inPlace ? expanded : undefined}
            onClick={press}
          >
            {label(target, false)}
          </Button>
        ))}
        {more > 0 && (
          <Button
            variant="inline"
            className="min-h-8 text-accent"
            aria-label={t("bible.inline.more", { count: more, verse })}
            aria-expanded={inPlace ? expanded : undefined}
            onClick={press}
          >
            {`+${more}`}
          </Button>
        )}
      </div>
      {expanded && <FullContent tool={tool} verse={verse} />}
    </VerseSidePanel>
  );
});

/** The content the sheet shows for the tool, without its head and switch; only mounted while it is open. */
function FullContent({ tool, verse }: { tool: PaneTool; verse: number }) {
  const render = use(StudyToolContext);
  return <div className="mt-2 flex flex-col">{render?.(tool, verse, true)}</div>;
}
