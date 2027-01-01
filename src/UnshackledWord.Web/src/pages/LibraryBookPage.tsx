import { memo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, Navigate, useLocation, useParams } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { StatusBadge } from "@/components/StatusBadge";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { authorName } from "@/lib/library/form";
import type { Book } from "@/lib/library/types";
import { useMediaQuery } from "@/lib/useMediaQuery";
import { BookNotice } from "./books/BookNotice";
import { DeleteBook } from "./books/DeleteBook";
import { BookNotes, type BookNotesHandle } from "./books/notes/BookNotes";
import { BookReading, ONE_COLUMN, useBookReading } from "./books/reading/BookReading";
import type { FocusRequest } from "./books/reading/useReadingActions";
import { bookId, useLibraryBook } from "./books/useLibraryBook";

/** `/books/:id`: a library book and the own reading of it (roadmap 0047). */
export function LibraryBookPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const id = bookId(useParams().id);
  const book = useLibraryBook(id);
  const [writing, setWriting] = useState(false);
  // deleted or merged elsewhere while a note is being written: the page stays until the dialog is closed
  const last = useRef<Book | null>(null);
  if (book.data) last.current = book.data;
  const shown = book.data ?? (writing && last.current?.id === id ? last.current : book.data);
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  if (id === 0 || shown === null) {
    return (
      <BookNotice>
        <h1 className="text-2xl font-semibold">{t("library.notFound")}</h1>
      </BookNotice>
    );
  }
  if (!shown) {
    return (
      <BookNotice>
        {book.isError ? (
          <FormError message={describeApiError(book.error, t("library.loadFailed"))} />
        ) : (
          <p className="text-fg-muted">{t("library.loading")}</p>
        )}
      </BookNotice>
    );
  }
  return <BookView book={shown} onWriting={setWriting} />;
}

const STATE_TONE = { open: "info", finished: "ok", abandoned: "neutral" } as const;

const BookView = memo(function BookView({
  book,
  onWriting,
}: {
  book: Book;
  onWriting: (writing: boolean) => void;
}) {
  const { t } = useTranslation();
  const reading = useBookReading(book);
  // "Seiten eintragen" on "Meine Bücher" goes straight to the form
  const focus: FocusRequest = useRef(useLocation().state?.record ? "to" : null);
  const oneColumn = useMediaQuery(ONE_COLUMN);
  const notes = useRef<BookNotesHandle>(null);
  const state = reading.data?.state;
  const authors = book.authors.map(authorName).join("; ");
  const publisher = [book.publisher?.name, book.publisher?.place].filter(Boolean).join(", ");
  const rows: [string, string | number | undefined][] = [
    ["authors", authors],
    ["publisher", publisher],
    ["year", book.year],
    ["edition", book.edition],
    [
      "pages",
      t("library.pageRange", {
        first: book.firstPage,
        last: book.lastPage,
        count: t("library.pages", { count: book.lastPage - book.firstPage + 1 }),
      }),
    ],
    ["isbn", book.isbns.join(", ")],
  ];
  // one column: with the data of the book at the end, out of the way of the daily form
  const edit = book.canEdit && (
    <>
      <Link to={`/books/${book.id}/edit`} className={`${buttonClasses()} pointer-coarse:min-h-11`}>
        {t("library.edit")}
      </Link>
      <DeleteBook book={book} />
    </>
  );
  return (
    <section className="mx-auto flex w-full max-w-6xl flex-col gap-4 md:p-4">
      <Link
        to={book.reading ? "/books" : "/books?tab=library"}
        className="self-start text-accent underline pointer-coarse:-my-2.5 pointer-coarse:py-2.5"
      >
        ← {t(book.reading ? "bookReading.mine" : "library.back")}
      </Link>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h1 className="text-2xl font-semibold">{book.title}</h1>
          {book.subtitle && <p className="text-lg">{book.subtitle}</p>}
          <p className="text-fg-muted">{authors}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2">
          {state && (
            <StatusBadge tone={STATE_TONE[state]}>{t(`bookReading.state.${state}`)}</StatusBadge>
          )}
          {!oneColumn && edit}
          {/* the card of the notes is far down in one column */}
          {oneColumn && (
            <Button className="pointer-coarse:min-h-11" onClick={() => notes.current?.write()}>
              {t("bookNotes.write")}
            </Button>
          )}
        </div>
      </div>
      <BookReading
        book={book}
        reading={reading.data}
        error={reading.error}
        focus={focus}
        notes={<BookNotes key={book.id} ref={notes} book={book} onWriting={onWriting} />}
        about={
          <div className="flex flex-col gap-4 rounded-lg border border-border bg-surface p-4">
            <h2 className="text-lg font-semibold">{t("library.about")}</h2>
            {book.description && <p className="whitespace-pre-line">{book.description}</p>}
            <dl className="grid grid-cols-3 gap-x-4 gap-y-1">
              {rows
                .filter(([, value]) => value)
                .map(([key, value]) => (
                  <div key={key} className="contents">
                    <dt className="text-fg-muted">{t(`library.data.${key}`)}</dt>
                    <dd className="col-span-2 break-words">{value}</dd>
                  </div>
                ))}
            </dl>
            {oneColumn && edit && <div className="flex flex-wrap gap-2">{edit}</div>}
          </div>
        }
      />
    </section>
  );
});
