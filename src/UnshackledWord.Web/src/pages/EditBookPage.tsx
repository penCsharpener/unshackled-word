import { useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Navigate, useNavigate, useParams } from "react-router";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { libraryKeys } from "@/lib/library/api";
import type { Book } from "@/lib/library/types";
import { BookForm } from "./books/BookForm";
import { BookNotice } from "./books/BookNotice";
import { bookId, useLibraryBook } from "./books/useLibraryBook";

/** `/books/:id/edit`: the form of `/books/new` for the creator of a book and the maintainers (roadmap 0047). */
export function EditBookPage() {
  const { t } = useTranslation();
  const { status, user } = useAuth();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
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
  let notice: string | undefined;
  // the form keeps what it starts with, so it must not start from an old answer
  if (!book.isFetchedAfterMount) notice = t("library.loading");
  else if (book.data && !book.data.canEdit) notice = t("library.notAllowed");
  if (notice || !book.data) {
    return (
      <BookNotice>
        {notice ? (
          <p>{notice}</p>
        ) : (
          <FormError message={describeApiError(book.error, t("library.loadFailed"))} />
        )}
      </BookNotice>
    );
  }
  const back = `/books/${id}`;
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <h1 className="text-2xl font-semibold">{t("library.editTitle")}</h1>
      <BookForm
        key={id}
        book={book.data}
        onSaved={(saved) => {
          // the answer of a save does not name the own reading
          queryClient.setQueryData<Book | null>(libraryKeys.book(id, user?.userId), (old) => ({
            ...saved,
            reading: old?.reading,
          }));
          navigate(back, { replace: true });
        }}
        onCancel={() => navigate(back)}
      />
    </section>
  );
}
