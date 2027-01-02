import { useQuery } from "@tanstack/react-query";
import { memo, useMemo, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { crossReferenceKey } from "@/components/CrossReferenceList";
import { Icon } from "@/components/Icon";
import { SimilarVerseList } from "@/components/SimilarVerseList";
import type { ActiveVerseStore } from "@/lib/bible/activeVerse";
import { verseCrossReferenceTextsQuery } from "@/lib/bible/queries";
import type { PassageTool } from "@/lib/bible/readerLayout";
import type {
  BibleStructureBook,
  CrossReference,
  SimilarVerseHit,
  VerseSimilarVerses,
} from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";
import { useTskFlash } from "./useTskFlash";
import { shownReferences, type TskTools, VerseReferences } from "./VerseReferences";

export interface VerseStudyPaneProps {
  tool: PassageTool;
  activeVerse: ActiveVerseStore;
  words: WordSelectionStore;
  bookId: number;
  chapter: number;
  level: number;
  /** e.g. "Philipper 4" */
  chapterLabel: string;
  books?: BibleStructureBook[];
  /** The chapter data of the tool has arrived; until then only the reference is shown. */
  ready: boolean;
  referencesByVerse: ReadonlyMap<number, CrossReference[]>;
  tsk: TskTools;
  linkSelection?: { verse: number; keys: string[] };
  similarByVerse: ReadonlyMap<number, VerseSimilarVerses>;
  onHoverSimilar: (verse: number, hit: SimilarVerseHit | undefined) => void;
  /** Starts a note on the verse; stable. Absent = no note button. */
  onNote?: (verse: number) => void;
  /** In the study sheet, whose header already names the verse and has the note button. */
  inSheet?: boolean;
}

/**
 * Cross references with their texts, or the similar verses, of the active verse. It subscribes to the active verse itself,
 * fills its container and scrolls inside it; it knows neither column nor sheet.
 */
export const VerseStudyPane = memo(function VerseStudyPane(props: VerseStudyPaneProps) {
  const { t } = useTranslation();
  const { tool, activeVerse, bookId, chapter, ready, similarByVerse, onHoverSimilar } = props;
  const verse = useSyncExternalStore(activeVerse.subscribe, activeVerse.verse);
  return (
    // biome-ignore lint/a11y/useSemanticElements: a labelled group of links, not a form fieldset
    <div
      role="group"
      aria-label={t(tool === "tsk" ? "bible.sidePanel.verseTsk" : "bible.sidePanel.verseSimilar", {
        verse,
      })}
      className="flex min-h-0 flex-1 flex-col font-sans text-sm"
    >
      {!props.inSheet && (
        <div className="flex items-center justify-between gap-2">
          <h2 className="font-scripture text-lg font-semibold">{`${props.chapterLabel},${verse}`}</h2>
          {props.onNote && (
            <Button
              variant="ghost"
              size="sm"
              className="text-fg-muted"
              aria-label={t("notes.addVerse", { verse })}
              title={t("notes.addVerse", { verse })}
              onClick={() => props.onNote?.(verse)}
            >
              <Icon name="noteAdd" size="md" />
            </Button>
          )}
        </div>
      )}
      {/* the key: another verse starts at its top, with nothing open or loaded further */}
      {ready && tool === "tsk" && <References key={verse} {...props} verse={verse} />}
      {ready && tool === "similar" && (
        <div key={verse} className="reader-pane-scroll">
          <SimilarVerseList
            source={
              similarByVerse.get(verse) ?? {
                hebRefId: 0,
                bibleBookId: bookId,
                chapter,
                verse,
                hits: [],
              }
            }
            books={props.books}
            onHoverHit={(hit) => onHoverSimilar(verse, hit)}
          />
        </div>
      )}
    </div>
  );
});

function References({
  verse,
  words,
  bookId,
  chapter,
  level,
  books,
  referencesByVerse,
  tsk,
  linkSelection,
}: VerseStudyPaneProps & { verse: number }) {
  const { t } = useTranslation();
  const all = referencesByVerse.get(verse);
  const references = useMemo(() => shownReferences(all, tsk), [all, tsk]);
  const preview = useMemo(
    () => ({ bookId, chapter, verse, level }),
    [bookId, chapter, verse, level],
  );
  const query = useQuery({
    ...verseCrossReferenceTextsQuery(bookId, chapter, verse, level),
    enabled: references.length > 0,
  });
  const texts = useMemo(
    () => new Map(query.data?.references.map((r) => [crossReferenceKey(r), r.verses])),
    [query.data],
  );
  const flash = useTskFlash({
    words,
    bookId,
    chapter,
    level,
    enabled: true,
    verse,
    referencesByVerse,
  });
  const keys = linkSelection?.verse === verse ? linkSelection.keys : undefined;
  const linkSelected = useMemo(() => new Set(keys), [keys]);
  return (
    <>
      <p role="status" className="text-xs text-fg-muted">
        {references.length === 0
          ? t(tsk.onlyHighlighted ? "bible.pane.noHighlighted" : "bible.pane.noReferences", {
              verse,
            })
          : t("bible.pane.references", { count: references.length })}
      </p>
      {query.isError && (
        <div role="alert" className="flex items-center gap-2 text-xs">
          <span>{t("bible.pane.textsError")}</span>
          <Button variant="ghost" size="sm" onClick={() => void query.refetch()}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      {(references.length > 0 || tsk.editable) && (
        <div className="reader-pane-scroll" aria-busy={query.isFetching}>
          <VerseReferences
            variant="passages"
            verse={verse}
            references={references}
            texts={texts}
            books={books}
            preview={preview}
            tools={tsk}
            linkSelected={linkSelected}
            flashKeys={flash?.keys}
          />
        </div>
      )}
    </>
  );
}
