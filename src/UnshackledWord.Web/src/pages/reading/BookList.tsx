import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import type { BookOverview } from "@/lib/reading/api";

export interface BookListProps {
  books: readonly BookOverview[];
  /** display name by book id */
  names: ReadonlyMap<number, string>;
  selected: number;
  onSelect: (bookId: number) => void;
}

/** One row per book with its progress bar; the chosen book is `aria-pressed`. */
export const BookList = memo(function BookList({
  books,
  names,
  selected,
  onSelect,
}: BookListProps) {
  const { t } = useTranslation();
  return (
    <ul className="grid gap-1 md:grid-cols-2 md:gap-x-4">
      {books.map((book) => {
        const name = names.get(book.bookId) ?? String(book.bookId);
        return (
          <li key={book.bookId}>
            <Button
              variant="ghost"
              aria-pressed={book.bookId === selected}
              aria-label={t("reading.overview.bookLabel", {
                name,
                read: book.read,
                total: book.total,
              })}
              onClick={() => onSelect(book.bookId)}
              className="w-full justify-start gap-3 px-2 py-2 text-left text-sm aria-pressed:bg-surface-muted aria-pressed:font-semibold"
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
            </Button>
          </li>
        );
      })}
    </ul>
  );
});
