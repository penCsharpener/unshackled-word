import { useCallback, useMemo } from "react";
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
  type BookPageLayout,
  type BookWord,
  DEFAULT_BOOK_GEOMETRY,
  layoutBook,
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

/** The reader in the book view: the pages of the open Bible book; the address follows the page (roadmap 0040). */
export function BookReaderPage({ books, chapterRef: ref }: BookReaderPageProps) {
  const { t, i18n } = useTranslation();
  const navigate = useNavigate();
  const location = useLocation();
  const reader = useReaderLevel();
  const font = useBookFont();
  const text = useBookText(reader.ready ? ref.bookId : null, reader.level);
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
  let anchor: number | "end" = 0;
  if (words) {
    if (state.bookAt) anchor = findWord(words, state.bookAt);
    else if (state.bookEnd) anchor = "end";
    else anchor = words.findIndex((w) => w.chapter === ref.chapter);
    if (typeof anchor === "number") anchor = Math.max(0, anchor);
  }

  const move = useCallback(
    (index: number) => {
      const word = words?.[index];
      if (!words || !word) return;
      let offset = 0;
      while (
        words[index - offset - 1]?.chapter === word.chapter &&
        words[index - offset - 1]?.verse === word.verse
      ) {
        offset++;
      }
      navigate(chapterPath({ bookId: ref.bookId, chapter: word.chapter }), {
        replace: true,
        preventScrollReset: true,
        state: {
          bookAt: { chapter: word.chapter, verse: word.verse, offset },
        } satisfies BookLocationState,
      });
    },
    [words, ref.bookId, navigate],
  );

  const leave = useCallback(
    (step: -1 | 1) => {
      if (step === 1 && nextBook) {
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
    [nextBook, previousBook, navigate],
  );

  const rangeOf = useCallback(
    (page: BookPageLayout) => {
      const first = words?.[page.columns[0]?.start ?? 0];
      const last = words?.[(page.columns[page.columns.length - 1]?.end ?? 1) - 1];
      if (!first || !last) return "";
      const from = `${bookName(book, i18n.language)} ${first.chapter},${first.verse}`;
      return `${from} – ${last.chapter},${last.verse}`;
    },
    [words, book, i18n.language],
  );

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
        bookId={book.id}
        geometry={geometry}
        pages={pages}
        words={words}
        anchor={anchor}
        rangeOf={rangeOf}
        hasPreviousBook={!!previousBook}
        hasNextBook={!!nextBook}
        onMove={move}
        onLeave={leave}
      >
        {status}
      </BookView>
    </>
  );
}
