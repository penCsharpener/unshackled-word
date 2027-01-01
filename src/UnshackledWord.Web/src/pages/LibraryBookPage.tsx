import { useTranslation } from "react-i18next";
import { Link, Navigate, useParams } from "react-router";
import { buttonClasses } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { authorName } from "@/lib/library/form";
import type { Book } from "@/lib/library/types";
import { BookNotice } from "./books/BookNotice";
import { DeleteBook } from "./books/DeleteBook";
import { bookId, useLibraryBook } from "./books/useLibraryBook";

/** `/books/:id`: the data of a library book (roadmap 0047). */
export function LibraryBookPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const id = bookId(useParams().id);
  const book = useLibraryBook(id);
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  if (id === 0 || book.data === null) {
    return (
      <BookNotice>
        <h1 className="text-2xl font-semibold">{t("library.notFound")}</h1>
      </BookNotice>
    );
  }
  if (!book.data) {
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
  return <BookView book={book.data} />;
}

function BookView({ book }: { book: Book }) {
  const { t } = useTranslation();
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
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <Link to="/books" className="self-start text-accent underline">
        ← {t("library.back")}
      </Link>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h1 className="text-2xl font-semibold">{book.title}</h1>
          {book.subtitle && <p className="text-lg">{book.subtitle}</p>}
          <p className="text-fg-muted">{authors}</p>
        </div>
        {book.canEdit && (
          <div className="flex gap-2">
            <Link to={`/books/${book.id}/edit`} className={buttonClasses()}>
              {t("library.edit")}
            </Link>
            <DeleteBook book={book} />
          </div>
        )}
      </div>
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
      </div>
    </section>
  );
}
