import { useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { ReadingPassSwitcher } from "@/components/ReadingPassSwitcher";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { useAuth } from "@/lib/auth/AuthContext";
import { bookName, chapterPath } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import type { ChapterRef } from "@/lib/bible/types";
import { scrollToId } from "@/lib/quality/scroll";
import { readingApi } from "@/lib/reading/api";
import { usePasses, usePassOverview } from "@/lib/reading/queries";
import { chapterVerses, firstUnreadVerse, resumeChapter } from "@/lib/reading/resume";
import { BookList } from "./reading/BookList";
import { ChapterPanel } from "./reading/ChapterPanel";
import { ChapterTiles } from "./reading/ChapterTiles";

const positive = (value: string | null) => {
  const number = Number(value);
  return Number.isInteger(number) && number > 0 ? number : undefined;
};

/**
 * Reading progress (`/reading`, roadmap 0038.3f and 0038.4f): read-through switcher, total, "Weiterlesen", books with a
 * bar each, the chapters of the chosen book and the verse grid of the chosen chapter. Book and chapter live in the URL, so
 * the browser back button returns to the previous choice. Login only.
 */
export function ReadingPage() {
  const { t, i18n } = useTranslation();
  const { status } = useAuth();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const passes = usePasses();
  const structure = useBibleStructure();
  const [problem, setProblem] = useState("");
  const [opening, setOpening] = useState(false);

  const list = passes.data;
  const pinned = positive(params.get("pass"));
  const viewed =
    list?.find((pass) => pass.id === pinned) ?? list?.find((pass) => pass.isActive) ?? list?.at(-1);
  const overviewQuery = usePassOverview(viewed?.id);
  const overview = overviewQuery.data;
  // the chapter marked last when the page opened; if it followed every tick, taking one back could switch the chapter
  const landing = useRef<{ passId: number; chapter?: ChapterRef }>(undefined);
  if (overview && landing.current?.passId !== overview.passId && overviewQuery.isFetchedAfterMount)
    landing.current = { passId: overview.passId, chapter: overview.lastChapter };
  const last =
    overview && landing.current?.passId === overview.passId
      ? landing.current.chapter
      : overview?.lastChapter;

  const names = useMemo(
    () => new Map((structure.data ?? []).map((book) => [book.id, bookName(book, i18n.language)])),
    [structure.data, i18n.language],
  );

  // chosen book and chapter: URL first, then the chapter marked last, then the first chapter
  const books = overview?.books ?? [];
  const wanted = { book: positive(params.get("book")), chapter: positive(params.get("chapter")) };
  const book =
    books.find((b) => b.bookId === wanted.book) ??
    books.find((b) => b.bookId === last?.bookId) ??
    books[0];
  const sameBook = book?.bookId === wanted.book;
  const chapter =
    book?.chapters.find(
      (c) => c.chapter === (sameBook ? wanted.chapter : (last?.chapter ?? wanted.chapter)),
    ) ?? book?.chapters[0];
  const total = chapter?.total ?? 0;
  const firstVerse = chapter?.firstVerse;
  const verses = useMemo(() => chapterVerses({ total, firstVerse }), [total, firstVerse]);

  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;

  const choose = (bookId: number, chapterNumber: number) =>
    setParams(
      (previous) => {
        const next = new URLSearchParams(previous);
        next.set("book", String(bookId));
        next.set("chapter", String(chapterNumber));
        return next;
      },
      { preventScrollReset: true },
    );
  // the chapters sit below all books: go there, for the keyboard too
  const chooseBook = (bookId: number) => {
    choose(bookId, 1);
    scrollToId("reading-chapters");
    document.getElementById("reading-chapters")?.focus({ preventScroll: true });
  };
  // in a long book (Psalms on a phone) the verses are out of sight below the tiles
  const chooseChapter = (bookId: number, chapterNumber: number) => {
    choose(bookId, chapterNumber);
    const panel = document.getElementById("reading-panel");
    if (panel && panel.getBoundingClientRect().top > window.innerHeight * 0.8)
      scrollToId("reading-panel");
  };
  const pin = (id: number | undefined) =>
    setParams(
      (previous) => {
        const next = new URLSearchParams(previous);
        if (id === undefined) next.delete("pass");
        else next.set("pass", String(id));
        return next;
      },
      { replace: true, preventScrollReset: true },
    );

  // only from the active read-through: the reader would show and mark that one, not the viewed one
  const target = overview && viewed?.isActive ? resumeChapter(overview) : undefined;
  const targetName = target ? `${names.get(target.bookId) ?? ""} ${target.chapter}`.trim() : "";
  const continueReading = async () => {
    if (!target || !viewed) return;
    setProblem("");
    setOpening(true);
    try {
      // right after a tick, or with a cached overview, the shown target is old
      const latest = overviewQuery.isFetching
        ? (await overviewQuery.refetch({ cancelRefetch: false, throwOnError: true })).data
        : overview;
      const next = latest && resumeChapter(latest);
      if (!next) return;
      const data = next.partial ? await readingApi.chapter(next, undefined, viewed.id) : undefined;
      const verse = data ? firstUnreadVerse(next.verses, data.verses) : undefined;
      navigate(`${chapterPath(next)}${verse && verse !== next.verses[0] ? `#v${verse}` : ""}`);
    } catch {
      setProblem(t("reading.overview.resumeFailed"));
    } finally {
      setOpening(false);
    }
  };

  const percent = overview && overview.total > 0 ? (overview.read / overview.total) * 100 : 0;
  const reference = book && chapter ? `${names.get(book.bookId) ?? ""} ${chapter.chapter}` : "";

  return (
    <section className="mx-auto flex w-full max-w-4xl flex-col gap-6 p-4">
      <h1 className="text-2xl font-semibold">{t("reading.overview.title")}</h1>

      {passes.isError && <FormError message={t("reading.overview.error")} />}
      {list && <ReadingPassSwitcher passes={list} viewedId={viewed?.id} onViewed={pin} />}
      {list?.length === 0 && (
        <EmptyState>
          <p>{t("reading.overview.emptyPass")}</p>
          <Link
            to={chapterPath({ bookId: 1, chapter: 1 })}
            className={buttonClasses({ size: "sm" })}
          >
            {t("reading.overview.resume")}
          </Link>
        </EmptyState>
      )}

      {viewed && overviewQuery.isError && (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <FormError message={t("reading.overview.error")} />
          <Button size="sm" onClick={() => overviewQuery.refetch()}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      {viewed && !overview && !overviewQuery.isError && (
        <p className="text-fg-muted">{t("reading.overview.loading")}</p>
      )}

      {viewed && overview && (
        <>
          <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
            <div className="min-w-0 flex-1">
              <ReadingProgressBar
                read={overview.read}
                total={overview.total}
                label={t("reading.overview.total", {
                  read: overview.read.toLocaleString(i18n.language),
                  total: overview.total.toLocaleString(i18n.language),
                  percent: Math.floor(percent),
                })}
              />
            </div>
            <Button
              variant="primary"
              className={viewed.isActive ? "" : "hidden"}
              disabled={!target || opening}
              onClick={() => void continueReading()}
              title={
                target ? t("reading.overview.resumeHint", { reference: targetName }) : undefined
              }
            >
              {target ? t("reading.overview.resume") : t("reading.overview.resumeDone")}
            </Button>
          </div>
          {target && (
            <p className="-mt-4 text-sm text-fg-muted">
              {t("reading.overview.resumeHint", { reference: targetName })}
            </p>
          )}
          <FormError message={problem} />

          <section aria-labelledby="reading-books" className="flex flex-col gap-2">
            <h2 id="reading-books" className="font-semibold">
              {t("reading.overview.books")}
            </h2>
            <BookList
              books={books}
              names={names}
              selected={book?.bookId ?? 0}
              onSelect={chooseBook}
            />
          </section>

          {book && chapter && (
            <>
              <section aria-labelledby="reading-chapters" className="flex flex-col gap-2">
                <h2
                  id="reading-chapters"
                  tabIndex={-1}
                  className="scroll-mt-20 font-semibold outline-none"
                >
                  {t("reading.overview.chapters", { book: names.get(book.bookId) ?? "" })}
                </h2>
                <ChapterTiles
                  chapters={book.chapters}
                  selected={chapter.chapter}
                  onSelect={(number) => chooseChapter(book.bookId, number)}
                />
              </section>
              <ChapterPanel
                passId={viewed.id}
                chapter={{ bookId: book.bookId, chapter: chapter.chapter }}
                verses={verses}
                reference={reference}
                disabled={viewed.finishedAt !== undefined}
              />
            </>
          )}
        </>
      )}
    </section>
  );
}
