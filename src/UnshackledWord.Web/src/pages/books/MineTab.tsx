import { useQuery } from "@tanstack/react-query";
import { memo, useCallback, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { authorName } from "@/lib/library/form";
import { readingKeys, readingsApi } from "@/lib/readings/api";
import { dueText, formatDay } from "@/lib/readings/format";
import type { Reading, ReadingState } from "@/lib/readings/types";
import { RemoveReading } from "./RemoveReading";

const GROUPS: ReadingState[] = ["open", "finished", "abandoned"];

/** "Meine Bücher": the own readings by state, in the order of the server. */
export function MineTab() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const [removing, setRemoving] = useState<Reading | null>(null);
  const panel = useRef<HTMLDivElement>(null);
  const list = useQuery({
    queryKey: readingKeys.list(user?.userId),
    queryFn: ({ signal }) => readingsApi.list(signal),
    staleTime: 0,
  });
  const close = useCallback(() => setRemoving(null), []);
  // the button that opened the question is gone
  const removed = useCallback(() => {
    setRemoving(null);
    setTimeout(() => panel.current?.focus());
  }, []);

  if (!list.data) {
    return list.isError ? (
      <div className="flex flex-col items-start gap-2">
        <FormError message={describeApiError(list.error, t("bookReading.listFailed"))} />
        <Button onClick={() => void list.refetch()}>{t("library.retry")}</Button>
      </div>
    ) : (
      <p className="text-fg-muted">{t("bookReading.loading")}</p>
    );
  }
  const readings = list.data;
  return (
    <div ref={panel} tabIndex={-1} className="flex flex-col gap-6">
      {readings.length === 0 && (
        <EmptyState title={t("bookReading.emptyTitle")}>
          <div className="flex flex-col items-start gap-3">
            <p>{t("bookReading.empty")}</p>
            <div className="flex flex-wrap gap-2">
              <Link to="/books?tab=library" className={buttonClasses({ variant: "primary" })}>
                {t("bookReading.toLibrary")}
              </Link>
              <Link to="/books/new" className={buttonClasses()}>
                {t("library.add")}
              </Link>
            </div>
          </div>
        </EmptyState>
      )}
      {GROUPS.map((state) => {
        const group = readings.filter((reading) => reading.state === state);
        return (
          group.length > 0 && (
            <section key={state} className="flex flex-col gap-3">
              <h2 className="text-lg font-semibold">{t(`bookReading.state.${state}`)}</h2>
              <ul className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                {group.map((reading) => (
                  <MineItem key={reading.id} reading={reading} onRemove={setRemoving} />
                ))}
              </ul>
            </section>
          )
        );
      })}
      <RemoveReading reading={removing} onClose={close} onRemoved={removed} />
    </div>
  );
}

const MineItem = memo(function MineItem({
  reading,
  onRemove,
}: {
  reading: Reading;
  onRemove: (reading: Reading) => void;
}) {
  const { t, i18n } = useTranslation();
  const { book, numbers, state, closedOn } = reading;
  const due = dueText(t, numbers);
  return (
    <li className="flex min-w-0 flex-col gap-2 rounded-lg border border-border bg-surface p-3">
      <Link
        to={`/books/${book.id}`}
        className="flex grow flex-col gap-2 rounded-md hover:bg-surface-muted"
      >
        <span className="flex min-w-0 flex-col">
          <span className="font-semibold break-words">{book.title}</span>
          <span className="text-sm text-fg-muted">{book.authors.map(authorName).join("; ")}</span>
        </span>
        <ReadingProgressBar
          read={numbers.pagesRead}
          total={numbers.pagesTotal}
          label={t("bookReading.ofPages", {
            read: numbers.pagesRead,
            count: numbers.pagesTotal,
          })}
        />
        {state === "open" && due && <span className="text-sm text-fg-muted">{due}</span>}
        {state !== "open" && closedOn && (
          <span className="text-sm text-fg-muted">
            {t(`bookReading.closedOn.${state}`, { date: formatDay(closedOn, i18n.language) })}
          </span>
        )}
      </Link>
      <div className="flex flex-wrap items-center gap-2">
        {state === "open" && numbers.pagesRemaining > 0 && (
          // below the two columns of the book page, where its form is not in view
          <Link
            to={`/books/${book.id}`}
            state={{ record: true }}
            aria-label={t("bookReading.recordNamed", { title: book.title })}
            className={`lg:hidden pointer-coarse:min-h-11 ${buttonClasses({ size: "sm" })}`}
          >
            {t("bookReading.record")}
          </Link>
        )}
        <Button
          variant="ghost"
          size="sm"
          className="ms-auto pointer-coarse:min-h-11"
          aria-label={t("bookReading.removeNamed", { title: book.title })}
          onClick={() => onRemove(reading)}
        >
          {t("bookReading.remove")}
        </Button>
      </div>
    </li>
  );
});
