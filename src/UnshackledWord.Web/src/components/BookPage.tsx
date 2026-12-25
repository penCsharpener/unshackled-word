import { Fragment, memo, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import {
  type BookGeometry,
  type BookPageLayout,
  type BookTextLine,
  PAGE_METRICS,
  pageSide,
  pageSize,
  usedLines,
} from "@/lib/bible/bookLayout";

/** Puts CSS custom properties on an element (no inline styles); `index.css` turns them into lengths. */
const properties = (values: Record<`--${string}`, number>) => (element: HTMLElement | null) => {
  if (!element) return;
  for (const [name, value] of Object.entries(values)) {
    element.style.setProperty(name, String(value));
  }
};

/**
 * What the reader puts into a page instead of plain text (the word index is that of the laid out book). Stable functions,
 * otherwise every render of the view renders the pages; what changes on them is subscribed to by what they return.
 */
export interface BookPageContent {
  renderWord: (index: number, text: string) => ReactNode;
  /** A verse number in the margin, or the chapter number that stands for verse 1; `index` is a word of the line. */
  renderNumber: (index: number, verse: number, label: number) => ReactNode;
  /** What else stands in the margin of a line holding the words `from` to `to` (both included): note markers. */
  renderMargin?: (from: number, to: number) => ReactNode;
}

function TextLine({
  line,
  chapterInMargin,
  content,
}: {
  line: BookTextLine;
  chapterInMargin: boolean;
  content?: BookPageContent;
}) {
  const first = line.items.find((item) => item.word !== null)?.word ?? 0;
  const last = line.items.findLast((item) => item.word !== null)?.word ?? first;
  const chapter =
    line.chapter !== undefined &&
    (content ? content.renderNumber(first, 1, line.chapter) : line.chapter);
  const outside = chapterInMargin && line.chapter !== undefined;
  return (
    <div
      ref={properties({
        "--book-indent": line.indent,
        "--book-word-spacing": line.wordSpacing,
        "--book-lines": line.height,
      })}
      className="book-line"
    >
      {line.chapter !== undefined && !outside && <span className="book-chapter">{chapter}</span>}
      {(line.verses.length > 0 || outside || content?.renderMargin) && (
        <span className="book-margin">
          {content?.renderMargin?.(first, last)}
          {outside && <span className="book-margin-chapter">{chapter}</span>}
          {line.verses.length > 0 && (
            <span className="book-verses">
              {line.verses.map((verse, index) => (
                <Fragment key={verse}>
                  {index > 0 && " "}
                  {content ? content.renderNumber(first, verse, verse) : verse}
                </Fragment>
              ))}
            </span>
          )}
        </span>
      )}
      {line.items.map((item, index) => (
        <Fragment key={item.word ?? `star-${index}`}>
          {index > 0 && " "}
          {item.word === null ? (
            <span aria-hidden="true" className="text-fg-muted">
              {item.text}
            </span>
          ) : content ? (
            content.renderWord(item.word, item.text)
          ) : (
            item.text
          )}
        </Fragment>
      ))}
    </div>
  );
}

export interface BookPageProps {
  /** Absent: the empty page beside a single first or last page. */
  page?: BookPageLayout;
  /** Side of an absent page. */
  side?: "left" | "right";
  geometry: BookGeometry;
  /** Passage on the page, printed in its head. */
  range: string;
  /** Absent: plain text. */
  content?: BookPageContent;
}

/** One printed page: head with page number (outer side) and passage, then the columns. Odd pages are left pages. */
export const BookPage = memo(function BookPage({
  page,
  side = "right",
  geometry,
  range,
  content,
}: BookPageProps) {
  const { t } = useTranslation();
  const size = pageSize(geometry);
  // a printed column that does not fit makes its page higher: nothing is cut off
  const lines = Math.max(
    geometry.linesPerColumn,
    ...(page?.columns.map((column) => usedLines(column.lines)) ?? []),
  );
  const dimensions = properties({
    "--book-page-w": size.width,
    "--book-page-h": size.height + (lines - geometry.linesPerColumn) * PAGE_METRICS.lineHeight,
    "--book-column-w": geometry.columnWidth,
  });
  if (!page) return <div ref={dimensions} className="book-page" data-side={side} />;
  const left = pageSide(page) === "left";
  const number = <span className="font-semibold">{page.number}</span>;
  return (
    <section
      ref={dimensions}
      aria-label={t("bible.book.page", { page: page.number, range })}
      className="book-page"
      data-side={left ? "left" : "right"}
    >
      <p className="book-head">
        {left && number}
        <span className="book-range">{range}</span>
        {!left && number}
      </p>
      {page.columns.map((column, index) => (
        <div
          // biome-ignore lint/suspicious/noArrayIndexKey: a page has its columns in place
          key={index}
          lang="de"
          ref={properties({ "--book-column": index, "--book-tracking": column.tracking ?? 0 })}
          className="book-column"
          // verse numbers stand in the outer margin
          data-margin={
            geometry.columns === 2 ? (index === 0 ? "left" : "right") : left ? "left" : "right"
          }
        >
          {column.lines.map((line, row) =>
            line.kind === "space" ? (
              <div
                // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a column never move
                key={row}
                ref={properties({ "--book-lines": line.height })}
                className="book-gap"
              />
            ) : line.kind === "title" ? (
              // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a column never move
              <h2 key={row} className="book-title">
                <span>{line.text}</span>
              </h2>
            ) : (
              <TextLine
                // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a column never move
                key={row}
                line={line}
                chapterInMargin={geometry.chapterInMargin}
                content={content}
              />
            ),
          )}
        </div>
      ))}
    </section>
  );
});
