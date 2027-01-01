import { useQuery } from "@tanstack/react-query";
import { type ReactNode, useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import type { Book } from "@/lib/library/types";
import { readingKeys, readingsApi } from "@/lib/readings/api";
import { formatDay } from "@/lib/readings/format";
import type { Reading } from "@/lib/readings/types";
import { useMediaQuery } from "@/lib/useMediaQuery";
import { BookGoals } from "./BookGoals";
import { EntryForm } from "./EntryForm";
import { EntryList } from "./EntryList";
import { OpenNumbers } from "./OpenNumbers";
import { PageRangeCard } from "./PageRangeCard";
import { ProgressCard } from "./ProgressCard";
import { type FocusRequest, type ReadingActions, useReadingActions } from "./useReadingActions";

/** Below `lg`, where the two columns stand below each other. */
export const ONE_COLUMN = "(width < 64rem)";

const CARD = "flex flex-col gap-3 rounded-lg border border-border bg-surface p-4";

/** The caller's reading of a book; null when the book is not started. */
export function useBookReading(book: Book) {
  const { user } = useAuth();
  const id = book.reading?.id;
  const query = useQuery({
    queryKey: readingKeys.one(id ?? 0, user?.userId),
    queryFn: ({ signal }) => readingsApi.one(id ?? 0, signal),
    enabled: id !== undefined && !!user,
    // the pages may have been recorded on another device
    staleTime: 0,
  });
  return id === undefined ? { ...query, data: null } : query;
}

/**
 * The reading part of the book page, as the cells of its two columns: progress and entries first, then the own pages,
 * the end of the reading and `about` in the second column. In one column the form for the pages comes first, which is
 * what the page is opened for with the book in hand; once every page is recorded there is nothing left to enter.
 */
export function BookReading({
  book,
  reading,
  error,
  focus,
  about,
  notes,
}: {
  book: Book;
  reading: Reading | null | undefined;
  error: unknown;
  focus: FocusRequest;
  about: ReactNode;
  /** Below the entries; there in every state of the reading. */
  notes: ReactNode;
}) {
  const { t } = useTranslation();
  const actions = useReadingActions(book.id, focus);
  const open = reading?.state === "open";
  const full = open && reading.numbers.pagesRemaining === 0;
  const formFirst = useMediaQuery(ONE_COLUMN) && !full;
  const progress = open && (
    <ProgressCard key="progress" numbers={reading.numbers}>
      {full && (
        <div className="flex flex-wrap items-center justify-between gap-2 rounded-md bg-surface-muted p-3">
          <p>{t("bookReading.allRecorded")}</p>
          <MarkRead reading={reading} actions={actions} primary />
        </div>
      )}
      <OpenNumbers key={reading.id} reading={reading} change={actions.change} busy={actions.busy} />
    </ProgressCard>
  );
  const record = open && (
    <section key="record" className={CARD}>
      <h2 className="text-lg font-semibold">{t("bookReading.record")}</h2>
      <EntryForm key={reading.id} reading={reading} focus={focus} />
    </section>
  );
  return (
    <div className="grid grid-cols-1 items-start gap-4 lg:grid-cols-3">
      <div className="flex min-w-0 flex-col gap-4 lg:col-span-2">
        {reading === undefined ? (
          error ? (
            <FormError message={describeApiError(error, t("bookReading.loadFailed"))} />
          ) : (
            <p className="text-fg-muted">{t("bookReading.loading")}</p>
          )
        ) : reading === null ? (
          <NotStarted book={book} actions={actions} />
        ) : open ? (
          <>
            {formFirst ? [record, progress] : [progress, record]}
            <EntryList key={reading.id} reading={reading} />
          </>
        ) : (
          <Closed reading={reading} actions={actions} focus={focus} />
        )}
        {notes}
      </div>
      <div className="flex min-w-0 flex-col gap-4">
        {open && (
          <>
            <PageRangeCard
              key={reading.id}
              reading={reading}
              change={actions.change}
              busy={actions.busy}
            />
            <section className={CARD}>
              <h2 className="text-lg font-semibold">{t("bookReading.end")}</h2>
              <p className="text-sm text-fg-muted">{t("bookReading.endHelp")}</p>
              <div className="flex flex-wrap gap-2">
                {!full && <MarkRead reading={reading} actions={actions} />}
                <Button
                  className="pointer-coarse:min-h-11"
                  variant="ghost"
                  disabled={actions.busy}
                  onClick={() =>
                    actions.change(
                      reading,
                      { state: "abandoned" },
                      t("bookReading.gaveUp"),
                      "reopen",
                    )
                  }
                >
                  {t("bookReading.giveUp")}
                </Button>
              </div>
            </section>
          </>
        )}
        {reading && <BookGoals readingId={reading.id} />}
        {about}
      </div>
    </div>
  );
}

function MarkRead({
  reading,
  actions,
  primary = false,
}: {
  reading: Reading;
  actions: ReadingActions;
  primary?: boolean;
}) {
  const { t } = useTranslation();
  return (
    <Button
      className="pointer-coarse:min-h-11"
      variant={primary ? "primary" : "secondary"}
      disabled={actions.busy}
      onClick={() =>
        actions.change(reading, { state: "finished" }, t("bookReading.markedRead"), "reopen")
      }
    >
      {t("bookReading.markRead")}
    </Button>
  );
}

function NotStarted({ book, actions }: { book: Book; actions: ReadingActions }) {
  const { t } = useTranslation();
  return (
    <section className={CARD}>
      <h2 className="text-lg font-semibold">{t("bookReading.notStarted")}</h2>
      <p>{t("bookReading.notStartedText", { count: book.lastPage - book.firstPage + 1 })}</p>
      <div className="flex flex-wrap gap-2">
        <Button
          className="pointer-coarse:min-h-11"
          variant="primary"
          disabled={actions.busy}
          onClick={() => actions.create("open")}
        >
          {t("bookReading.start")}
        </Button>
        <Button
          className="pointer-coarse:min-h-11"
          disabled={actions.busy}
          onClick={() => actions.create("finished")}
        >
          {t("bookReading.markRead")}
        </Button>
      </div>
      <p className="text-sm text-fg-muted">{t("bookReading.readEarlier")}</p>
    </section>
  );
}

/** A finished or given up reading: its entries stay, read-only, until it is reopened. */
function Closed({
  reading,
  actions,
  focus,
}: {
  reading: Reading;
  actions: ReadingActions;
  focus: FocusRequest;
}) {
  const { t, i18n } = useTranslation();
  const date = reading.closedOn ? formatDay(reading.closedOn, i18n.language) : "";
  const entries = reading.entries ?? [];
  const recorded = entries.reduce((sum, entry) => sum + entry.newPages, 0);
  const finished = reading.state === "finished";
  const reopen = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (focus.current !== "reopen") return;
    focus.current = null;
    reopen.current?.focus();
  });
  return (
    <>
      <ProgressCard numbers={reading.numbers}>
        <p>
          {finished
            ? `${t("bookReading.finishedOn", { date })} ${
                recorded > 0
                  ? t("bookReading.recorded", { count: recorded })
                  : t("bookReading.nothingRecorded")
              }`
            : t("bookReading.abandonedOn", { date })}
        </p>
        <div className="flex flex-wrap gap-2">
          <Button
            className="pointer-coarse:min-h-11"
            ref={reopen}
            disabled={actions.busy}
            onClick={() =>
              actions.change(reading, { state: "open" }, t("bookReading.reopened"), "to")
            }
          >
            {t("bookReading.reopen")}
          </Button>
          <Button
            className="pointer-coarse:min-h-11"
            disabled={actions.busy}
            onClick={() => actions.create("open")}
          >
            {t("bookReading.readAgain")}
          </Button>
          {!finished && <MarkRead reading={reading} actions={actions} />}
        </div>
      </ProgressCard>
      {entries.length > 0 && <EntryList key={reading.id} reading={reading} />}
    </>
  );
}
