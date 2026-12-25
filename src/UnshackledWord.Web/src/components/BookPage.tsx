import { Fragment, memo } from "react";
import { useTranslation } from "react-i18next";
import type { BookGeometry, BookPageLayout, BookTextLine } from "@/lib/bible/bookLayout";
import { pageSize } from "@/lib/bible/bookLayout";

/** Puts CSS custom properties on an element (no inline styles); `index.css` turns them into lengths. */
const properties = (values: Record<`--${string}`, number>) => (element: HTMLElement | null) => {
  if (!element) return;
  for (const [name, value] of Object.entries(values)) {
    element.style.setProperty(name, String(value));
  }
};

function TextLine({ line }: { line: BookTextLine }) {
  return (
    <div
      ref={properties({
        "--book-indent": line.indent,
        "--book-word-spacing": line.wordSpacing,
        "--book-lines": line.height,
      })}
      className="book-line"
    >
      {line.chapter !== undefined && <span className="book-chapter">{line.chapter}</span>}
      {line.verses.length > 0 && <span className="book-verses">{line.verses.join(" ")}</span>}
      {line.items.map((item, index) => (
        <Fragment key={item.word ?? `star-${index}`}>
          {index > 0 && " "}
          {item.word === null ? (
            <span aria-hidden="true" className="text-fg-muted">
              {item.text}
            </span>
          ) : (
            item.text
          )}
        </Fragment>
      ))}
    </div>
  );
}

export interface BookPageProps {
  /** Absent: the empty right page of a book with an odd page count. */
  page?: BookPageLayout;
  geometry: BookGeometry;
  /** Passage on the page, printed in its head. */
  range: string;
}

/** One printed page: head with page number (outer side) and passage, then the columns. Odd pages are left pages. */
export const BookPage = memo(function BookPage({ page, geometry, range }: BookPageProps) {
  const { t } = useTranslation();
  const size = pageSize(geometry);
  const dimensions = properties({
    "--book-page-w": size.width,
    "--book-page-h": size.height,
    "--book-column-w": geometry.columnWidth,
  });
  if (!page) return <div ref={dimensions} className="book-page" data-side="right" />;
  const left = page.number % 2 === 1;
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
          key={column.start}
          lang="de"
          ref={properties({ "--book-column": index })}
          className="book-column"
          // verse numbers stand in the outer margin
          data-margin={
            geometry.columns === 2 ? (index === 0 ? "left" : "right") : left ? "left" : "right"
          }
        >
          {column.lines.map((line, row) =>
            line.kind === "title" ? (
              // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a column never move
              <h2 key={row} className="book-title">
                <span>{line.text}</span>
              </h2>
            ) : (
              // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a column never move
              <TextLine key={row} line={line} />
            ),
          )}
        </div>
      ))}
    </section>
  );
});
