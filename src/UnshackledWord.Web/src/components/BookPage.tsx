import { Fragment, memo, type ReactNode } from "react";
import { useTranslation } from "react-i18next";
import {
  type BookColumn,
  type BookGeometry,
  type BookLineItem,
  type BookPageLayout,
  type BookTextLine,
  PAGE_METRICS,
  pageSide,
  pageSize,
  titleLines,
  usedLines,
} from "@/lib/bible/bookLayout";
import type { ColumnWords } from "@/lib/bible/colorMeasure";

/** Puts CSS custom properties on an element (no inline styles); `index.css` turns them into lengths. */
const properties = (values: Record<`--${string}`, number>) => (element: HTMLElement | null) => {
  if (!element) return;
  for (const [name, value] of Object.entries(values)) {
    element.style.setProperty(name, String(value));
  }
};

/**
 * What the reader puts into a page instead of plain text (the word index is that of the laid out book, always a German
 * word). Words of the original text have their own function; its numbers get the first word of their verse. Stable functions,
 * otherwise every render of the view renders the pages; what changes on them is subscribed to by what they return.
 */
export interface BookPageContent {
  /** `part`: the word is broken over two lines, `text` is its beginning with the hyphen or its rest. */
  renderWord: (index: number, text: string, part?: BookLineItem["part"]) => ReactNode;
  /** A verse number in the margin, or the chapter number that stands for verse 1; `index` is a word of the line. */
  renderNumber: (index: number, verse: number, label: number) => ReactNode;
  /** A word of the original text or the LXX with an id; absent: plain text. */
  renderOriginal?: (item: BookLineItem) => ReactNode;
  /** What else stands in the margin of a line holding the words `from` to `to` (both included): note markers. German only. */
  renderMargin?: (from: number, to: number) => ReactNode;
  /** What is drawn behind a column with German words (colour tags): the first child of the column. */
  renderSurface?: (words: ColumnWords, margin: "left" | "right") => ReactNode;
  /** The same behind a column of original text, from its words with an id. */
  renderOriginalSurface?: (items: BookLineItem[], margin: "left" | "right") => ReactNode;
}

/** The German words of a column; `undefined` if it holds none. */
function columnWords({ lines }: BookColumn): ColumnWords | undefined {
  const items = lines.flatMap((line) =>
    line.kind === "text" && !line.script ? line.items.filter((item) => item.word !== null) : [],
  );
  const first = items[0];
  const last = items.at(-1);
  if (first?.word == null || last?.word == null) return undefined;
  return {
    first: first.word,
    last: last.word,
    cutStart: first.part === "end",
    cutEnd: last.part === "start",
  };
}

const originalItems = ({ lines }: BookColumn): BookLineItem[] =>
  lines.flatMap((line) =>
    line.kind === "text" && line.script ? line.items.filter((item) => item.id !== undefined) : [],
  );

const directionOf = (lang: string) => (lang === "he" ? "rtl" : "ltr");

/** Language of a column: that of its first line of text. */
const languageOf = (column: BookColumn) =>
  column.lines.find((line) => line.kind === "text")?.script?.lang ?? "de";

/** An item of a line of original text: a word, the dash of a verse without text, or what belongs to an addition. */
function OriginalItem({ item, content }: { item: BookLineItem; content?: BookPageContent }) {
  const { t } = useTranslation();
  if (item.verse?.missing && item.id === undefined && !item.addition) {
    return (
      <span
        title={t(item.verse.lxx ? "bible.sidePanel.lxx.absent" : "bible.book.text.missing")}
        className="text-fg-muted"
      >
        {item.text}
      </span>
    );
  }
  const word = item.id === undefined ? item.text : (content?.renderOriginal?.(item) ?? item.text);
  if (!item.addition) return word;
  return (
    <span
      title={item.addition === "label" ? t("bible.sidePanel.lxx.addition") : undefined}
      className={item.addition === "label" ? "text-accent" : "text-fg-muted"}
      data-addition={item.addition}
    >
      {word}
    </span>
  );
}

function TextLine({
  line,
  lang,
  chapterInMargin,
  content,
}: {
  line: BookTextLine;
  /** Language of the column. */
  lang: string;
  chapterInMargin: boolean;
  content?: BookPageContent;
}) {
  const { script } = line;
  // in the original text the items count other words: the German ones are known by the verse
  const wordOf = (item?: BookLineItem) => item?.verse?.start ?? item?.word;
  const first = wordOf(line.items.find((item) => item.word !== null)) ?? 0;
  const last = wordOf(line.items.findLast((item) => item.word !== null)) ?? first;
  // what hangs on a broken word stands beside its beginning
  const own = line.items[0]?.part === "end" ? first + 1 : first;
  const chapter =
    line.chapter !== undefined &&
    (content ? content.renderNumber(first, 1, line.chapter) : line.chapter);
  const outside = chapterInMargin && line.chapter !== undefined;
  const markers = script ? undefined : content?.renderMargin;
  const numberOf = (verse: number) => {
    const own = line.items.find((item) => item.verse?.verse === verse)?.verse;
    const number = content ? content.renderNumber(own?.start ?? first, verse, verse) : verse;
    return own?.missing ? <span className="book-missing">{number}</span> : number;
  };
  return (
    <div
      ref={properties({
        "--book-indent": line.indent,
        "--book-word-spacing": line.wordSpacing,
        "--book-lines": line.height,
        ...(script && { "--book-text-size": script.size, "--book-text-line": script.lineHeight }),
      })}
      className="book-line"
      data-script={script?.lang}
      // where the Testaments meet, a column holds lines of both languages
      lang={script && script.lang !== lang ? script.lang : undefined}
      dir={script && script.lang !== lang ? directionOf(script.lang) : undefined}
    >
      {line.chapter !== undefined && !outside && <span className="book-chapter">{chapter}</span>}
      {(line.verses.length > 0 || outside || markers) && (
        <span className="book-margin">
          {own <= last && markers?.(own, last)}
          {outside && <span className="book-margin-chapter">{chapter}</span>}
          {line.verses.length > 0 && (
            <span className="book-verses">
              {line.verses.map((verse, index) => (
                <Fragment key={verse}>
                  {index > 0 && " "}
                  {numberOf(verse)}
                </Fragment>
              ))}
            </span>
          )}
        </span>
      )}
      {line.items.map((item, index) => (
        <Fragment key={item.word ?? `star-${index}`}>
          {index > 0 && !item.glued && " "}
          {item.word === null ? (
            <span aria-hidden="true" className="text-fg-muted">
              {item.text}
            </span>
          ) : script ? (
            <OriginalItem item={item} content={content} />
          ) : content ? (
            content.renderWord(item.word, item.text, item.part)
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
  /** Numbers the lines on the side of the columns without verse numbers: between two, beside a single one. */
  ruler?: boolean;
}

/** One printed page: head with page number (outer side) and passage, then the columns. Odd pages are left pages. */
export const BookPage = memo(function BookPage({
  page,
  side = "right",
  geometry,
  range,
  content,
  ruler = false,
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
  // the title of a book stands above the text: its lines are counted, but not numbered
  const title = titleLines(page.columns[0]);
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
      {page.columns.map((column, index) => {
        const lang = languageOf(column);
        // verse numbers stand in the outer margin
        const margin =
          geometry.columns === 2 ? (index === 0 ? "left" : "right") : left ? "left" : "right";
        const words = content?.renderSurface && columnWords(column);
        const original = content?.renderOriginalSurface && originalItems(column);
        return (
          <div
            // biome-ignore lint/suspicious/noArrayIndexKey: a page has its columns in place
            key={index}
            lang={lang}
            dir={lang === "he" ? "rtl" : undefined}
            ref={properties({ "--book-column": index, "--book-tracking": column.tracking ?? 0 })}
            className="book-column"
            data-margin={margin}
          >
            {words && content?.renderSurface?.(words, margin)}
            {original && original.length > 0 && content?.renderOriginalSurface?.(original, margin)}
            {column.lines.map((line, row) =>
              line.kind === "space" ? (
                <div
                  // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a column never move
                  key={row}
                  ref={properties({ "--book-lines": line.height })}
                  className="book-gap"
                />
              ) : line.kind === "title" ? (
                <h2
                  // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a column never move
                  key={row}
                  // the title stays German
                  {...(lang !== "de" && { lang: "de", dir: "ltr" })}
                  className="book-title"
                  data-wide={line.wide ? "" : undefined}
                >
                  <span>{line.text}</span>
                </h2>
              ) : (
                <TextLine
                  // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a column never move
                  key={row}
                  line={line}
                  lang={lang}
                  chapterInMargin={geometry.chapterInMargin}
                  content={content}
                />
              ),
            )}
          </div>
        );
      })}
      {ruler && (
        <div
          aria-hidden="true"
          className="book-ruler"
          data-side={geometry.columns === 2 || left ? "right" : "left"}
        >
          {Array.from({ length: lines }, (_, row) => (
            // biome-ignore lint/suspicious/noArrayIndexKey: the lines are counted
            <span key={row} data-fifth={(row + 1) % 5 === 0 ? "" : undefined}>
              {row < title ? "" : row + 1}
            </span>
          ))}
        </div>
      )}
    </section>
  );
});
