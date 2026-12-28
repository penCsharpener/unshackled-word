import { memo, type ReactNode, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { OriginalVerse } from "@/components/OriginalVerse";
import { SyntaxVerse } from "@/components/SyntaxVerse";
import { VerseSidePanel } from "@/components/VerseSidePanel";
import {
  type LxxForm,
  lxxBlocks,
  lxxOriginalWords,
  lxxReference,
  unitsOfForm,
} from "@/lib/bible/lxx";
import type { OriginalSelectHandler } from "@/lib/bible/originalMark";
import type { SpeakerStore } from "@/lib/bible/speakers";
import type { SyntaxHoverStore } from "@/lib/bible/syntaxHover";
import type {
  BibleStructureBook,
  ChapterOriginalVerse,
  GetChapterOriginalsResponse,
  LxxElbVerse,
  SyntaxTarget,
  SyntaxVerseData,
  SyntaxWord,
} from "@/lib/bible/types";
import type { WordSelectionStore } from "@/lib/bible/wordSelection";

const NO_SYNTAX_WORDS: SyntaxWord[] = [];

export interface VerseSideProps {
  mode: "original" | "syntax" | "lxx";
  verse: number;
  /** In a side column: the verse number stands beside the words, as in the German text. */
  numbered?: boolean;
  bookId: number;
  chapter: number;
  /** e.g. "Johannes 3,1" */
  reference: string;
  books?: BibleStructureBook[];
  /** `original`: words and language of the verse (absent = none) */
  original?: ChapterOriginalVerse;
  language: "greek" | "hebrew";
  lexicon?: GetChapterOriginalsResponse["lexicon"];
  /** Open and hovered word: each original word subscribes to its own mark. */
  words: WordSelectionStore;
  /** A click on an original word (`original`, `syntax`); absent = the words link to their Strong's page. Stable. */
  onSelectOriginal?: OriginalSelectHandler;
  /** Speaker colours of the Hebrew and Greek words, and through their links of the Septuagint words. */
  speakers?: SpeakerStore;
  /** original word ids matched by the marked search (roadmap 0029.2f) */
  searchIds?: ReadonlySet<number>;
  /** `original`: edition filter of the Grundtext panel (null = all words) */
  edition?: string | null;
  /** `original`, book view with the original text on its pages: the German words of the verse stand here instead. */
  german?: ReactNode;
  /** `syntax` (roadmap 0033.5f): MACULA syntax of the verse (absent = no word of the verse in MACULA); the words come from `original` */
  syntax?: SyntaxVerseData;
  /** `syntax`: hover store of the chapter, never changes (hover must not re-render the page) */
  syntaxStore?: SyntaxHoverStore;
  /** `syntax`: stable per chapter */
  onSyntaxNavigate?: (target: SyntaxTarget) => void;
  /** `lxx` (roadmap 0028.4f): the verse's Septuagint units in reading order (absent or empty = not in the LXX) */
  lxx?: LxxElbVerse;
  /** `lxx`, Daniel: the text form to show (units without a form always show) */
  lxxForm?: LxxForm;
  /** `lxx` (roadmap 0028.10f): an LXX word is hovered or focused (`undefined` = none anymore); the reader marks its linked Hebrew and German words. */
  onHoverLxxWord?: (verse: number, lxxWordId: number | undefined) => void;
}

/**
 * The study content of one verse that stands in its row: the Grundtext, the Septuagint or the syntax. Verweise and Ähnlich
 * are not here: see `VerseRefsRow`, `VerseRefsCompact` and `VerseStudyPane`. Memoised.
 */
export const VerseSide = memo(function VerseSide({
  mode,
  verse,
  numbered = false,
  bookId,
  chapter,
  reference,
  books,
  original,
  language,
  lexicon,
  words,
  onSelectOriginal,
  speakers,
  searchIds,
  edition = null,
  german,
  syntax,
  syntaxStore,
  onSyntaxNavigate,
  lxx,
  lxxForm = "th",
  onHoverLxxWord,
}: VerseSideProps) {
  const { t, i18n } = useTranslation();
  const tagAt = useMemo(() => ({ bookId, chapter, verse }), [bookId, chapter, verse]);
  const hoverLxxWord = useMemo(
    () => onHoverLxxWord && ((id: number | undefined) => onHoverLxxWord(verse, id)),
    [onHoverLxxWord, verse],
  );

  const verseNumber = numbered
    ? { verse, rtl: mode !== "lxx" && language === "hebrew" }
    : undefined;

  if (mode === "syntax") {
    return (
      <VerseSidePanel
        mode="syntax"
        label={t("bible.sidePanel.verseSyntax", { verse })}
        verseNumber={verseNumber}
      >
        {original && original.words.length > 0 && syntaxStore && onSyntaxNavigate ? (
          <SyntaxVerse
            verse={verse}
            bookId={bookId}
            chapter={chapter}
            language={language}
            steps={original.words}
            words={syntax?.words ?? NO_SYNTAX_WORDS}
            store={syntaxStore}
            books={books}
            onNavigate={onSyntaxNavigate}
            selection={words}
            onSelectWord={onSelectOriginal}
            speakers={speakers}
          />
        ) : (
          <p className="text-fg-muted">{t("bible.sidePanel.noOriginal")}</p>
        )}
      </VerseSidePanel>
    );
  }

  if (mode === "lxx") {
    const units = unitsOfForm(lxx?.units ?? [], lxxForm);
    return (
      <VerseSidePanel
        mode="lxx"
        label={t("bible.sidePanel.verseLxx", { verse })}
        verseNumber={verseNumber}
      >
        {units.length === 0 ? (
          <p className="text-fg-muted">{t("bible.sidePanel.lxx.absent")}</p>
        ) : (
          <div className="flex flex-col gap-2">
            {lxxBlocks(units).map((block) =>
              block.kind === "addition" ? (
                <section
                  key={block.units[0]?.lxxVerseId}
                  aria-label={t("bible.sidePanel.lxx.addition")}
                  className="rounded-md border border-border bg-surface-muted px-3 py-2"
                >
                  <h3 className="text-xs font-medium text-fg-muted">
                    {t("bible.sidePanel.lxx.addition")}
                  </h3>
                  <OriginalVerse
                    variant="margin"
                    data={{
                      language: "lxx",
                      originalWords: lxxOriginalWords(block.units, books, i18n.language),
                    }}
                    reference={reference}
                    tagAt={tagAt}
                    speakers={speakers}
                    selection={words}
                    onHoverWord={hoverLxxWord}
                  />
                </section>
              ) : (
                <div key={block.unit.lxxVerseId}>
                  {block.unit.differsFromHebrew && (
                    <p className="text-xs text-fg-muted">
                      {t("bible.sidePanel.lxx.label", {
                        reference: lxxReference(block.unit, books, i18n.language),
                      })}
                    </p>
                  )}
                  <OriginalVerse
                    variant="margin"
                    data={{
                      language: "lxx",
                      originalWords: lxxOriginalWords([block.unit], books, i18n.language),
                    }}
                    reference={reference}
                    tagAt={tagAt}
                    speakers={speakers}
                    selection={words}
                    onHoverWord={hoverLxxWord}
                  />
                </div>
              ),
            )}
          </div>
        )}
      </VerseSidePanel>
    );
  }

  if (german !== undefined) {
    return (
      <VerseSidePanel mode="original" label={t("bible.sidePanel.verseGerman", { verse })}>
        <p className="relative font-scripture text-lg leading-relaxed">{german}</p>
      </VerseSidePanel>
    );
  }

  return (
    <VerseSidePanel
      mode="original"
      label={t("bible.sidePanel.verseOriginal", { verse })}
      verseNumber={verseNumber}
    >
      {original && original.words.length > 0 ? (
        <OriginalVerse
          variant="margin"
          data={{ language, originalWords: original.words }}
          lexicon={lexicon}
          reference={reference}
          tagAt={tagAt}
          selection={words}
          onSelectWord={onSelectOriginal}
          speakers={speakers}
          searchIds={searchIds}
          onHoverWord={(id) => words.hoverOriginals(id === undefined ? [] : [id])}
          edition={edition}
        />
      ) : (
        <p className="text-fg-muted">{t("bible.sidePanel.noOriginal")}</p>
      )}
    </VerseSidePanel>
  );
});
