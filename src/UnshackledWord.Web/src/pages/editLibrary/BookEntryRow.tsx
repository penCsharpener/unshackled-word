import { memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import type { Book } from "@/lib/library/types";
import { bookEntry } from "./entries";
import { MergeDialog } from "./MergeDialog";

/** A book with the ways to its page and form, and the merge. */
export const BookEntryRow = memo(function BookEntryRow({ book }: { book: Book }) {
  const { t } = useTranslation();
  const [merging, setMerging] = useState(false);
  const shown = bookEntry(book);

  return (
    <li className="flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border bg-surface p-3">
      <span className="flex min-w-0 flex-col">
        <Link to={`/books/${book.id}`} className="font-semibold text-accent hover:underline">
          {book.title}
        </Link>
        <span className="text-sm text-fg-muted">{shown.detail}</span>
      </span>
      <span className="flex flex-wrap gap-2">
        <Link
          to={`/books/${book.id}/edit`}
          aria-label={`${t("library.edit")}: ${book.title}`}
          className={buttonClasses({ size: "sm" })}
        >
          {t("library.edit")}
        </Link>
        <Button
          size="sm"
          aria-label={`${t("library.manage.merge")}: ${book.title}`}
          onClick={() => setMerging(true)}
        >
          {t("library.manage.merge")}
        </Button>
      </span>
      {merging && <MergeDialog kind="books" subject={shown} onClose={() => setMerging(false)} />}
    </li>
  );
});
