import { useCallback, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, Navigate, useNavigate, useSearchParams } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { ReadingPassSwitcher } from "@/components/ReadingPassSwitcher";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { Switch } from "@/components/Switch";
import { useAuth } from "@/lib/auth/AuthContext";
import { bookName, chapterPath } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import { readingApi } from "@/lib/reading/api";
import { useMarkBook, usePasses, usePassOverview } from "@/lib/reading/queries";
import { chapterVerses, firstUnreadVerse, resumeChapter } from "@/lib/reading/resume";
import { BookList } from "./reading/BookList";
import { ChapterPanel } from "./reading/ChapterPanel";

const positive = (value: string | null) => {
  const number = Number(value);
  return Number.isInteger(number) && number > 0 ? number : undefined;
};

/**
 * Reading progress (`/reading`, roadmap 0038.3f and 0038.4f): read-through switcher, total, "Weiterlesen" and the books,
 * each with a tick box and its chapters to tick; the verses of a chapter open in a dialog. `?book=` opens that book.
 * Login only.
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
  const [verseMode, setVerseMode] = useState(false);
  /** unticking deletes progress, so it is asked first */
  const [asked, setAsked] = useState<{ bookId: number; chapter?: number }>();
  const { mutate: markBook, isError: markFailed } = useMarkBook();

  const list = passes.data;
  const pinned = positive(params.get("pass"));
  const viewed =
    list?.find((pass) => pass.id === pinned) ?? list?.find((pass) => pass.isActive) ?? list?.at(-1);
  const overviewQuery = usePassOverview(viewed?.id);
  const overview = overviewQuery.data;
  const names = useMemo(
    () => new Map((structure.data ?? []).map((book) => [book.id, bookName(book, i18n.language)])),
    [structure.data, i18n.language],
  );

  const books = overview?.books ?? [];
  // the chapter whose verses are open lives in the URL: back closes the dialog, links can open it
  const wantedBook = positive(params.get("book"));
  const wantedChapter = positive(params.get("chapter"));
  const shown =
    wantedBook && wantedChapter ? { bookId: wantedBook, chapter: wantedChapter } : undefined;
  const shownChapter = books
    .find((b) => b.bookId === shown?.bookId)
    ?.chapters.find((c) => c.chapter === shown?.chapter);
  const total = shownChapter?.total ?? 0;
  const firstVerse = shownChapter?.firstVerse;
  const verses = useMemo(() => chapterVerses({ total, firstVerse }), [total, firstVerse]);

  const passId = viewed?.id;
  const language = i18n.language.startsWith("en") ? "en" : "de";
  const send = useCallback(
    (bookId: number, chapter: number | undefined, read: boolean) => {
      if (passId !== undefined) markBook({ bookId, chapter, read, passId, language });
    },
    [markBook, passId, language],
  );
  const onMark = useCallback(
    (bookId: number, chapter: number | undefined, read: boolean) => {
      if (read) send(bookId, chapter, true);
      else setAsked({ bookId, chapter });
    },
    [send],
  );
  const setParamsRef = useRef(setParams);
  setParamsRef.current = setParams;
  const onVerses = useCallback((bookId: number, chapter: number) => {
    setParamsRef.current(
      (previous) => {
        const next = new URLSearchParams(previous);
        next.set("book", String(bookId));
        next.set("chapter", String(chapter));
        return next;
      },
      { preventScrollReset: true },
    );
  }, []);
  const closeVerses = () =>
    setParams(
      (previous) => {
        const next = new URLSearchParams(previous);
        next.delete("chapter");
        return next;
      },
      { replace: true, preventScrollReset: true },
    );

  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;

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
  const nameOf = (ref: { bookId: number; chapter?: number }) =>
    `${names.get(ref.bookId) ?? ""} ${ref.chapter ?? ""}`.trim();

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
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h2 id="reading-books" className="font-semibold">
                {t("reading.overview.books")}
              </h2>
              <Switch checked={verseMode} onCheckedChange={setVerseMode}>
                {t("reading.overview.verseMode")}
              </Switch>
            </div>
            <p className="text-sm text-fg-muted">
              {t(verseMode ? "reading.overview.hintVerses" : "reading.overview.hintTick")}
            </p>
            {markFailed && <FormError message={t("reading.overview.markFailed")} />}
            <BookList
              key={overview.passId}
              books={books}
              names={names}
              initialOpen={wantedBook ?? overview.lastChapter?.bookId ?? books[0]?.bookId}
              verseMode={verseMode}
              disabled={viewed.finishedAt !== undefined}
              onMark={onMark}
              onVerses={onVerses}
            />
          </section>

          <Dialog
            open={shownChapter !== undefined}
            onClose={closeVerses}
            title={shown ? nameOf(shown) : ""}
          >
            {shown && shownChapter && (
              <ChapterPanel
                passId={viewed.id}
                chapter={shown}
                verses={verses}
                reference={nameOf(shown)}
                disabled={viewed.finishedAt !== undefined}
              />
            )}
          </Dialog>

          <Dialog
            open={asked !== undefined}
            onClose={() => setAsked(undefined)}
            title={t("reading.overview.untickTitle")}
            footer={
              <>
                <Button size="sm" onClick={() => setAsked(undefined)}>
                  {t("reading.overview.cancel")}
                </Button>
                <Button
                  size="sm"
                  variant="primary"
                  onClick={() => {
                    if (asked) send(asked.bookId, asked.chapter, false);
                    setAsked(undefined);
                  }}
                >
                  {t("reading.overview.untick")}
                </Button>
              </>
            }
          >
            <p>{asked && t("reading.overview.untickText", { reference: nameOf(asked) })}</p>
          </Dialog>
        </>
      )}
    </section>
  );
}
