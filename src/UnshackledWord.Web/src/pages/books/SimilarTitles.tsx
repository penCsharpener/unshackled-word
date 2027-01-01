import { useQuery } from "@tanstack/react-query";
import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { libraryApi, libraryKeys } from "@/lib/library/api";
import { authorName } from "@/lib/library/form";
import { useDebouncedValue } from "@/lib/useDebouncedValue";

const MIN_LENGTH = 4;
const SHOWN = 3;

/** Books of the library whose title is close to the typed one: a hint, it blocks nothing. */
export const SimilarTitles = memo(function SimilarTitles({
  title,
  ownId,
}: {
  title: string;
  ownId?: number;
}) {
  const { t } = useTranslation();
  const wanted = useDebouncedValue(title.trim().toLowerCase(), 400);
  const enabled = wanted.length >= MIN_LENGTH;
  const query = useQuery({
    queryKey: libraryKeys.search(wanted),
    queryFn: ({ signal }) => libraryApi.books(wanted, signal),
    enabled,
  });
  const similar = (enabled ? (query.data?.books ?? []) : [])
    .filter((book) => {
      const other = book.title.toLowerCase();
      return book.id !== ownId && (other.includes(wanted) || wanted.includes(other));
    })
    .slice(0, SHOWN);
  if (similar.length === 0) return null;
  return (
    <div className="text-sm text-fg-muted" aria-live="polite">
      <p>{t("library.similar")}</p>
      <ul>
        {similar.map((book) => (
          <li key={book.id}>
            <Link to={`/books/${book.id}`} className="text-accent underline">
              {book.title}
            </Link>
            {` · ${book.authors.map(authorName).join("; ")} · ${t("library.pages", {
              count: book.lastPage - book.firstPage + 1,
            })}`}
          </li>
        ))}
      </ul>
    </div>
  );
});
