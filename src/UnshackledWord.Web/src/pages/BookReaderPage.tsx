import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useNavigate } from "react-router";
import { BookChapterPicker } from "@/components/BookChapterPicker";
import { BookView } from "@/components/BookView";
import { Button } from "@/components/Button";
import { HeaderSlot } from "@/components/HeaderSlot";
import { ReaderViewMenu } from "@/components/ReaderViewMenu";
import { VersionMenu } from "@/components/VersionMenu";
import { trackRevisionLevel } from "@/lib/analytics";
import { useBookFont } from "@/lib/bible/bookFont";
import {
  activeWordOfPage,
  type BookWord,
  DEFAULT_BOOK_GEOMETRY,
  layoutBook,
  pageOfWord,
} from "@/lib/bible/bookLayout";
import { measureBookText } from "@/lib/bible/bookMeasure";
import { bookName, chapterCount, chapterPath } from "@/lib/bible/books";
import { useBookText } from "@/lib/bible/queries";
import type { BibleStructureBook, ChapterRef } from "@/lib/bible/types";
import { useReaderLevel } from "@/lib/revision/readerLevel";

/** Position of a turned page, kept in the history entry: it survives a reload and a change of the version. */
interface BookLocationState {
  bookAt?: { chapter: number; verse: number; offset: number };
  bookEnd?: boolean;
}

/** Index of the word at a stored position; without that verse the start of the chapter. */
function findWord(words: readonly BookWord[], at: NonNullable<BookLocationState["bookAt"]>) {
  const verse = words.findIndex((w) => w.chapter === at.chapter && w.verse === at.verse);
  if (verse < 0) return words.findIndex((w) => w.chapter === at.chapter);
  let index = verse;
  while (index < verse + at.offset && words[index + 1]?.verse === at.verse) index++;
  return index;
}

export interface BookReaderPageProps {
  books: BibleStructureBook[];
  chapterRef: ChapterRef;
}

/** The reader in the book view: one page of the open Bible book; the address follows the page (roadmap 0040). */
export function BookReaderPage({ books, chapterRef: ref }: BookReaderPageProps) {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const reader = useReaderLevel();
  const font = useBookFont();
  const text = useBookText(reader.ready ? ref.bookId : null, reader.level);
  const [turned, setTurned] = useState<-1 | 1>();
  const sorted = useMemo(() => [...books].sort((a, b) => a.id - b.id), [books]);
  const at = sorted.findIndex((b) => b.id === ref.bookId);
  const book = sorted[at] as BibleStructureBook;
  const previousBook = sorted[at - 1];
  const nextBook = sorted[at + 1];
  const geometry = DEFAULT_BOOK_GEOMETRY;

  const words = text.data;
  // the printed book is German, whatever the language of the interface
  const pages = useMemo(
    () =>
      words && font.status === "ready"
        ? layoutBook({ title: book.nameDe, words, geometry, measure: measureBookText })
        : undefined,
    [words, font.status, book.nameDe],
  );

  const state = (location.state ?? {}) as BookLocationState;
  let index = 0;
  if (pages && words) {
    if (state.bookAt) index = pageOfWord(pages, findWord(words, state.bookAt));
    else if (state.bookEnd) index = pages.length - 1;
    else
      index = pageOfWord(
        pages,
        Math.max(
          0,
          words.findIndex((w) => w.chapter === ref.chapter),
        ),
      );
  }
  const page = pages?.[index];

  const toPage = useCallback(
    (target: number) => {
      const next = pages?.[target];
      if (!next || !words) return;
      const active = activeWordOfPage(words, next);
      const word = words[active] as BookWord;
      const start = next.columns[0]?.start ?? 0;
      // the position is the first word of the page: the active verse may begin after a turn of the page
      const first = words[start] as BookWord;
      let offset = 0;
      while (
        words[start - offset - 1]?.chapter === first.chapter &&
        words[start - offset - 1]?.verse === first.verse
      ) {
        offset++;
      }
      navigate(chapterPath({ bookId: ref.bookId, chapter: word.chapter }), {
        replace: true,
        preventScrollReset: true,
        state: {
          bookAt: { chapter: first.chapter, verse: first.verse, offset },
        } satisfies BookLocationState,
      });
    },
    [pages, words, ref.bookId, navigate],
  );

  const turn = useCallback(
    (step: -1 | 1) => {
      if (!pages) return;
      setTurned(step);
      if (pages[index + step]) {
        toPage(index + step);
      } else if (step === 1 && nextBook) {
        navigate(chapterPath({ bookId: nextBook.id, chapter: 1 }), {
          replace: true,
          preventScrollReset: true,
        });
      } else if (step === -1 && previousBook) {
        navigate(chapterPath({ bookId: previousBook.id, chapter: chapterCount(previousBook) }), {
          replace: true,
          preventScrollReset: true,
          state: { bookEnd: true } satisfies BookLocationState,
        });
      }
    },
    [pages, index, toPage, nextBook, previousBook, navigate],
  );

  // the last page of the previous book is only known after its layout: then the address follows it
  const arrivedAtEnd = state.bookEnd === true && pages !== undefined;
  const latest = useRef(toPage);
  latest.current = toPage;
  useEffect(() => {
    if (arrivedAtEnd && pages) latest.current(pages.length - 1);
  }, [arrivedAtEnd, pages]);

  const range = useMemo(() => {
    if (!page || !words) return "";
    const first = words[page.columns[0]?.start ?? 0];
    const last = words[(page.columns[page.columns.length - 1]?.end ?? 1) - 1];
    if (!first || !last) return "";
    const name = bookName(book, i18n.language);
    const from = `${name} ${first.chapter},${first.verse}`;
    return `${from} – ${last.chapter},${last.verse}`;
  }, [page, words, book, i18n.language]);

  const retry = (message: string, onRetry: () => void) => (
    <div role="alert" className="flex flex-wrap items-center gap-4">
      <p>{message}</p>
      <Button variant="secondary" onClick={onRetry}>
        {t("bible.retry")}
      </Button>
    </div>
  );
  const status =
    font.status === "error" ? (
      retry(t("bible.book.fontError"), font.retry)
    ) : text.isError ? (
      retry(t("bible.chapter.error"), () => void text.refetch())
    ) : words && words.length === 0 ? (
      <p className="text-fg-muted">{t("bible.chapter.empty")}</p>
    ) : (
      <p role="status" className="text-fg-muted">
        {t("bible.chapter.loading")}
      </p>
    );

  return (
    <>
      <title>{`${bookName(book, i18n.language)} ${ref.chapter} – ${t("app.name")}`}</title>
      <BookChapterPicker
        books={books}
        currentBookId={book.id}
        currentChapter={ref.chapter}
        placement="header"
      />
      <HeaderSlot slot="version">
        <VersionMenu
          levels={reader.levels}
          value={reader.level}
          onChange={(level) => {
            reader.setLevel(level);
            trackRevisionLevel(level);
          }}
        />
        <ReaderViewMenu />
      </HeaderSlot>
      <h1 className="sr-only">{`${bookName(book, i18n.language)} ${ref.chapter}`}</h1>
      <BookView
        geometry={geometry}
        page={font.status === "ready" ? page : undefined}
        range={range}
        turned={turned}
        label={
          page
            ? t(page.number % 2 === 1 ? "bible.book.positionLeft" : "bible.book.positionRight", {
                page: page.number,
              })
            : ""
        }
        canPrevious={!!pages && (index > 0 || !!previousBook)}
        canNext={!!pages && (index < pages.length - 1 || !!nextBook)}
        onTurn={turn}
      >
        {status}
      </BookView>
    </>
  );
}
