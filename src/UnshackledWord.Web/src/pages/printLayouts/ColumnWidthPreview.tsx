import { useQuery } from "@tanstack/react-query";
import { memo, useMemo, useState } from "react";
import { useTranslation } from "react-i18next";
import { BookPage } from "@/components/BookPage";
import { Button } from "@/components/Button";
import { useBookFont } from "@/lib/bible/bookFont";
import {
  type BookGeometry,
  type BookPageLayout,
  type BookWord,
  layoutColumns,
  usedLines,
} from "@/lib/bible/bookLayout";
import { measureBookText } from "@/lib/bible/bookMeasure";
import { hyphenateGerman } from "@/lib/bible/hyphenation";
import { passageTextQuery } from "@/lib/bible/queries";
import type { GetPassageTextResponse } from "@/lib/bible/types";
import { PRINT_LAYOUT_LIMITS } from "@/lib/printLayouts/types";

/** Genesis 1:1-10. */
const SPAN = "1001001-1001010";

const wordsOf = (response: GetPassageTextResponse): BookWord[] =>
  response.passages.flatMap(({ verses }) =>
    verses.flatMap(({ verse, text }) =>
      text
        .split(/\s+/)
        .filter(Boolean)
        .map((word) => ({ book: 1, chapter: 1, verse, text: word })),
    ),
  );

const usable = (width: number) =>
  width >= PRINT_LAYOUT_LIMITS.minWidth && width <= PRINT_LAYOUT_LIMITS.maxWidth;

export interface ColumnWidthPreviewProps
  extends Pick<
    BookGeometry,
    "columnWidth" | "versePerLine" | "versePerLineChapters" | "chapterInMargin"
  > {}

/**
 * One column with Genesis 1:1-10 as the reader sets it, so that the width can be guessed: the type keeps its size when the
 * width changes, and the number of lines can be compared with the printed book. While the typed width is out of range the
 * last usable one stays; the text below always names the width shown.
 */
export const ColumnWidthPreview = memo(function ColumnWidthPreview({
  columnWidth,
  versePerLine,
  versePerLineChapters,
  chapterInMargin,
}: ColumnWidthPreviewProps) {
  const { t, i18n } = useTranslation();
  const font = useBookFont();
  const passage = useQuery(passageTextQuery(SPAN));
  const [width, setWidth] = useState(usable(columnWidth) ? columnWidth : 19);
  if (usable(columnWidth) && columnWidth !== width) setWidth(columnWidth);

  const words = useMemo(() => passage.data && wordsOf(passage.data), [passage.data]);
  const preview = useMemo(() => {
    if (!words || words.length === 0 || font.status !== "ready") return undefined;
    const geometry: BookGeometry = {
      columns: 1,
      linesPerColumn: 0,
      columnWidth: width,
      versePerLine,
      versePerLineChapters,
      chapterInMargin,
      indentParagraphs: false,
    };
    const [page] = layoutColumns({
      words,
      titles: new Map(),
      geometry,
      measure: measureBookText,
      hyphenate: hyphenateGerman,
      breaks: new Map(),
      pages: [
        {
          number: 1,
          side: "left",
          estimated: false,
          // as many lines as it takes: nothing is set tighter
          columns: [{ start: 0, end: words.length, lines: Number.POSITIVE_INFINITY }],
        },
      ],
    }) as [BookPageLayout];
    const lines = usedLines(page.columns[0]?.lines ?? []);
    return { page, lines, geometry: { ...geometry, linesPerColumn: lines } };
  }, [words, font.status, width, versePerLine, versePerLineChapters, chapterInMargin]);

  const failed = passage.isError || font.status === "error";
  return (
    <section
      aria-label={t("printLayouts.widthPreview.title")}
      className="flex min-w-0 flex-col gap-2 text-sm"
    >
      {preview ? (
        <>
          <p role="status">
            {t("printLayouts.widthPreview.lines", {
              width: width.toLocaleString(i18n.language),
              count: preview.lines,
            })}
          </p>
          <p className="text-fg-muted">{t("printLayouts.widthPreview.hint")}</p>
          <div className="book-width-preview">
            <BookPage
              page={preview.page}
              geometry={preview.geometry}
              range={t("printLayouts.widthPreview.range")}
            />
          </div>
        </>
      ) : failed ? (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <p>{t("printLayouts.widthPreview.failed")}</p>
          <Button
            size="sm"
            onClick={() => {
              if (passage.isError) void passage.refetch();
              if (font.status === "error") font.retry();
            }}
          >
            {t("bible.retry")}
          </Button>
        </div>
      ) : (
        <p className="text-fg-muted">{t("printLayouts.widthPreview.loading")}</p>
      )}
    </section>
  );
});
