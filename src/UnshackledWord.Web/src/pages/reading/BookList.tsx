import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Icon } from "@/components/Icon";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import type { BookOverview } from "@/lib/reading/api";
import { ChapterTiles } from "./ChapterTiles";

export interface BookListProps {
  books: readonly BookOverview[];
  /** display name by book id */
  names: ReadonlyMap<number, string>;
  /** the book that is open at first */
  initialOpen?: number;
  /** a tile opens the verses instead of ticking the chapter */
  verseMode: boolean;
  /** a finished read-through cannot be marked */
  disabled: boolean;
  /** tick (`read`) or untick a whole book, or one chapter of it; stable */
  onMark: (bookId: number, chapter: number | undefined, read: boolean) => void;
  /** stable */
  onVerses: (bookId: number, chapter: number) => void;
}

/** One expandable row per book: tick box, progress and, when open, the chapter tiles. */
export const BookList = memo(function BookList({
  books,
  names,
  initialOpen,
  ...row
}: BookListProps) {
  return (
    <ul className="flex flex-col gap-1">
      {books.map((book) => (
        <BookRow
          key={book.bookId}
          book={book}
          name={names.get(book.bookId) ?? String(book.bookId)}
          startOpen={book.bookId === initialOpen}
          {...row}
        />
      ))}
    </ul>
  );
});

type BookRowProps = Pick<BookListProps, "verseMode" | "disabled" | "onMark" | "onVerses"> & {
  book: BookOverview;
  name: string;
  startOpen: boolean;
};

const BookRow = memo(function BookRow({
  book,
  name,
  startOpen,
  verseMode,
  disabled,
  onMark,
  onVerses,
}: BookRowProps) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(startOpen);
  const full = book.total > 0 && book.read >= book.total;
  const state = full ? true : book.read > 0 ? "mixed" : false;
  const { bookId } = book;
  return (
    <li className="rounded-md border border-border">
      <div className="flex items-center gap-1 p-1">
        <Button
          variant="ghost"
          role="checkbox"
          aria-checked={state}
          aria-label={t("reading.overview.bookCheck", { name })}
          disabled={disabled}
          onClick={() => onMark(bookId, undefined, !full)}
          className="size-11 shrink-0 p-0!"
        >
          <span
            aria-hidden="true"
            className={`flex size-5 shrink-0 items-center justify-center rounded-sm border font-semibold ${
              state ? "border-read text-read" : "border-border"
            }`}
          >
            {state === true ? <Icon name="check" /> : state === "mixed" ? "–" : null}
          </span>
        </Button>
        <Button
          variant="ghost"
          aria-expanded={open}
          aria-label={t("reading.overview.bookLabel", { name, read: book.read, total: book.total })}
          onClick={() => setOpen((value) => !value)}
          className="min-w-0 flex-1 justify-start gap-3 px-2 py-2 text-left text-sm aria-expanded:font-semibold"
        >
          <span className="w-28 shrink-0 truncate">{name}</span>
          <span className="min-w-0 flex-1">
            <ReadingProgressBar
              read={book.read}
              total={book.total}
              label={t("reading.overview.bookCount", { read: book.read, total: book.total })}
              labelClassName="w-20 shrink-0 text-right"
            />
          </span>
          <Icon name={open ? "up" : "down"} />
        </Button>
      </div>
      {open && (
        <section aria-label={t("reading.overview.chapters", { book: name })} className="p-2">
          <ChapterTiles
            chapters={book.chapters}
            toggles={!verseMode}
            disabled={disabled && !verseMode}
            onSelect={(chapter) => {
              const found = book.chapters.find((c) => c.chapter === chapter);
              if (verseMode) onVerses(bookId, chapter);
              else if (found) onMark(bookId, chapter, found.read < found.total);
            }}
          />
        </section>
      )}
    </li>
  );
});
