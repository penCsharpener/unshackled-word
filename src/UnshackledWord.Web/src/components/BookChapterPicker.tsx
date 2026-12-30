import {
  type KeyboardEvent,
  memo,
  type ReactNode,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { createPortal } from "react-dom";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { adjacentChapter, bookName, chapterCount, chapterPath } from "@/lib/bible/books";
import {
  buildPickerColumns,
  isArrowKey,
  moveInPicker,
  type PickerSlot,
} from "@/lib/bible/pickerLayout";
import type { BibleStructureBook, ChapterRef, Testament } from "@/lib/bible/types";
import { usePickerSlot } from "@/lib/pickerSlot";
import { Button, buttonClasses } from "./Button";
import { Icon } from "./Icon";

export interface BookChapterPickerProps {
  /** undefined while loading: renders a disabled trigger */
  books: BibleStructureBook[] | undefined;
  currentBookId?: number;
  currentChapter?: number;
  /** link target of a chapter; defaults to the reader (`chapterPath`) */
  chapterHref?: (ref: ChapterRef) => string;
  /** the chapters are buttons that call this instead of links, for a choice inside a form (`placement="page"` only) */
  onChoose?: (ref: ChapterRef) => void;
  /** `popover` (default): trigger with a popover; `inline`: the content alone, always shown (book overview) */
  mode?: "popover" | "inline";
  /** `header`: rendered into the middle of the header with the arrows to the neighbouring chapters (from 64rem) */
  placement?: "header" | "page";
}

type Step = "books" | "chapters";

function slotAttr(slot: PickerSlot): string {
  return slot.area === "book" ? `b:${slot.id}` : `c:${slot.chapter}`;
}

function slotOf(element: EventTarget | null): PickerSlot | null {
  if (!(element instanceof Element)) return null;
  const value = element.closest("[data-slot]")?.getAttribute("data-slot");
  if (!value) return null;
  const number = Number(value.slice(2));
  return value.startsWith("b:")
    ? { area: "book", id: number }
    : { area: "chapter", chapter: number };
}

/**
 * Book and chapter picker. From 64rem one popover with three fixed areas (Old Testament, New Testament,
 * chapters of the chosen book); choosing a book only exchanges the chapters, so nothing moves. Below 64rem
 * it fills the screen in two steps: the books of one testament, then the chapters with a back button.
 * Its state stays inside, so opening it does not render the page around it.
 */
function BookChapterPickerBase({
  books,
  currentBookId,
  currentChapter,
  chapterHref = chapterPath,
  onChoose,
  mode = "popover",
  placement = "page",
}: BookChapterPickerProps) {
  const { t, i18n } = useTranslation();
  const slot = usePickerSlot();
  const [open, setOpen] = useState(false);
  const wrapper = useRef<HTMLDivElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const header = placement === "header";

  useEffect(() => {
    if (!open) return;
    const onPointer = (event: PointerEvent) => {
      if (!wrapper.current?.contains(event.target as Node)) setOpen(false);
    };
    document.addEventListener("pointerdown", onPointer);
    return () => document.removeEventListener("pointerdown", onPointer);
  }, [open]);

  const language = i18n.language;
  const currentBook = books?.find((book) => book.id === currentBookId);
  const current: ChapterRef | undefined =
    currentBook && currentChapter ? { bookId: currentBook.id, chapter: currentChapter } : undefined;
  const reference = (ref: ChapterRef) => {
    const book = books?.find((candidate) => candidate.id === ref.bookId);
    return book ? `${bookName(book, language)} ${ref.chapter}` : "";
  };

  if (mode === "inline") {
    return (
      <PickerContent
        books={books}
        currentBookId={currentBookId}
        currentChapter={currentChapter}
        chapterHref={chapterHref}
        onChoose={onChoose}
        language={language}
      />
    );
  }

  const close = (restoreFocus: boolean) => {
    setOpen(false);
    if (restoreFocus) trigger.current?.focus();
  };
  const previous = books && current ? adjacentChapter(books, current, -1) : null;
  const next = books && current ? adjacentChapter(books, current, 1) : null;
  const arrow = (direction: "previous" | "next", target: ChapterRef | null): ReactNode => {
    const className = `${buttonClasses({ variant: "ghost", size: "sm" })} shrink-0 max-lg:hidden`;
    if (!target) {
      return (
        <span aria-disabled="true" className={`${className} opacity-50`}>
          <Icon name={direction} size="md" />
          <span className="sr-only">
            {t(direction === "previous" ? "bible.chapter.noPrevious" : "bible.chapter.noNext")}
          </span>
        </span>
      );
    }
    const label = t(`bible.chapter.${direction}`, { reference: reference(target) });
    return (
      <Link
        to={chapterHref(target)}
        aria-label={label}
        title={label}
        className={className}
        onClick={() => setOpen(false)}
      >
        <Icon name={direction} size="md" />
      </Link>
    );
  };

  const node = (
    <div ref={wrapper} className="flex min-w-0 items-center gap-1">
      {header && current && arrow("previous", previous)}
      <Button
        ref={trigger}
        variant="ghost"
        size="sm"
        className="min-w-0 gap-1! px-1.5!"
        disabled={!books}
        aria-haspopup="dialog"
        aria-expanded={open}
        title={t("bible.picker.label")}
        onClick={() => setOpen((value) => !value)}
      >
        <span className="truncate max-lg:whitespace-normal max-lg:text-left max-lg:leading-tight">
          {current
            ? reference(current)
            : books
              ? t("bible.picker.noBook")
              : t("bible.picker.loading")}
        </span>
        <Icon name="down" />
      </Button>
      {header && current && arrow("next", next)}
      {open && (
        <PickerContent
          popover
          books={books}
          currentBookId={currentBookId}
          currentChapter={currentChapter}
          chapterHref={chapterHref}
          onChoose={onChoose}
          language={language}
          onClose={close}
        />
      )}
    </div>
  );
  return header && slot ? createPortal(node, slot) : node;
}

export const BookChapterPicker = memo(BookChapterPickerBase);

interface PickerContentProps {
  books: BibleStructureBook[] | undefined;
  currentBookId?: number;
  currentChapter?: number;
  chapterHref: (ref: ChapterRef) => string;
  onChoose?: (ref: ChapterRef) => void;
  language: string;
  /** shown as a popover: Esc, close button and keyboard capture; `onClose(true)` returns the focus to the trigger */
  popover?: boolean;
  onClose?: (restoreFocus: boolean) => void;
}

function PickerContent({
  books,
  currentBookId,
  currentChapter,
  chapterHref,
  onChoose,
  language,
  popover = false,
  onClose,
}: PickerContentProps) {
  const { t } = useTranslation();
  const root = useRef<HTMLDivElement>(null);
  const columns = useMemo(() => buildPickerColumns(books ?? []), [books]);
  const columnIds = useMemo(
    () => [...columns.ot, ...columns.nt].map((column) => column.map((book) => book.id)),
    [columns],
  );
  const byId = useMemo(() => new Map((books ?? []).map((book) => [book.id, book])), [books]);
  const firstBookId = columnIds[0]?.[0];
  const [chosenId, setChosenId] = useState<number | undefined>(currentBookId);
  const chosen = byId.get(chosenId ?? firstBookId ?? 0);
  const [pickedTab, setTab] = useState<Testament>();
  const tab = pickedTab ?? chosen?.testament ?? "ot";
  const [step, setStep] = useState<Step>("books");
  const bookStop = chosen?.id ?? currentBookId ?? firstBookId;
  const count = chosen ? chapterCount(chosen) : 0;
  const chapterStop =
    chosen?.id === currentBookId && currentChapter && currentChapter <= count ? currentChapter : 1;

  const focusSlot = (slot: PickerSlot) =>
    root.current?.querySelector<HTMLElement>(`[data-slot="${slotAttr(slot)}"]`)?.focus();

  // Opens on the current chapter. Where that is hidden (the step with the books) the focus does not move
  // there, so the current book takes it.
  // biome-ignore lint/correctness/useExhaustiveDependencies: only when the picker opens
  useEffect(() => {
    if (!popover || bookStop === undefined) return;
    if (currentChapter && chosen?.id === currentBookId) {
      focusSlot({ area: "chapter", chapter: currentChapter });
      if (root.current?.contains(document.activeElement)) return;
    }
    focusSlot({ area: "book", id: bookStop });
  }, []);

  function chooseBook(book: BibleStructureBook) {
    setChosenId(book.id);
    setTab(book.testament);
    setStep("chapters");
    // on a narrow screen the books are gone now: the back button takes the focus
    requestAnimationFrame(() => root.current?.querySelector<HTMLElement>("[data-back]")?.focus());
  }

  function backToBooks() {
    setStep("books");
    requestAnimationFrame(() => {
      if (bookStop !== undefined) focusSlot({ area: "book", id: bookStop });
    });
  }

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    // the reader listens to the arrow keys, Esc and letters on the window: nothing gets past the open picker
    if (popover) event.stopPropagation();
    if (event.key === "Escape" && popover) {
      event.preventDefault();
      onClose?.(true);
      return;
    }
    if (!isArrowKey(event.key) || event.altKey || event.ctrlKey || event.metaKey) return;
    const from = slotOf(event.target);
    if (!from) return;
    event.preventDefault();
    const target = moveInPicker(from, event.key, columnIds, chosen?.id, count);
    if (target) focusSlot(target);
  }

  const renderBook = (book: BibleStructureBook) => {
    const isChosen = book.id === chosen?.id;
    return (
      <Button
        key={book.id}
        variant="ghost"
        size="sm"
        data-slot={`b:${book.id}`}
        tabIndex={book.id === bookStop ? 0 : -1}
        aria-pressed={isChosen}
        aria-current={book.id === currentBookId ? "true" : undefined}
        className={`w-full justify-start! px-1.5! text-left max-lg:py-2! lg:whitespace-nowrap ${
          isChosen ? "bg-surface-muted font-semibold" : ""
        } ${book.id === currentBookId ? "text-accent" : ""}`}
        onClick={() => chooseBook(book)}
      >
        {bookName(book, language)}
      </Button>
    );
  };

  const testamentArea = (testament: Testament, grid: BibleStructureBook[][], grow: string) => (
    <section
      aria-label={t(`bible.testament.${testament}`)}
      className={`min-w-0 ${grow} ${tab === testament ? "" : "max-lg:hidden"}`}
    >
      <h3 className="mb-2 hidden text-sm font-semibold text-fg-muted lg:block">
        {t(`bible.testament.${testament}`)}
      </h3>
      <div className="flex gap-1">
        {grid.map((column) => (
          <div key={column[0]?.id} className="flex min-w-0 flex-1 flex-col">
            {column.map(renderBook)}
          </div>
        ))}
      </div>
    </section>
  );

  const body = !books ? (
    <p className="p-4 text-fg-muted">{t("bible.picker.loading")}</p>
  ) : books.length === 0 ? (
    <p className="p-4 text-fg-muted">{t("bible.picker.empty")}</p>
  ) : (
    <>
      <div
        className={`flex min-w-0 flex-col gap-3 lg:flex-row lg:gap-4 lg:flex-58 ${
          step === "books" ? "" : "max-lg:hidden"
        }`}
      >
        <fieldset className="m-0 flex gap-2 border-0 p-0 lg:hidden">
          <legend className="sr-only">{t("bible.picker.books")}</legend>
          {(["ot", "nt"] as const).map((testament) => (
            <Button
              key={testament}
              variant="secondary"
              size="sm"
              className="flex-1"
              aria-pressed={tab === testament}
              onClick={() => setTab(testament)}
            >
              {t(`bible.testament.${testament}`)}
            </Button>
          ))}
        </fieldset>
        {testamentArea("ot", columns.ot, "lg:flex-33")}
        {testamentArea("nt", columns.nt, "lg:flex-29 lg:border-l lg:border-border lg:pl-4")}
      </div>
      <section
        aria-label={chosen ? t("bible.picker.chapters", { book: bookName(chosen, language) }) : ""}
        className={`flex min-h-0 min-w-0 flex-col lg:flex-29 lg:border-l lg:border-border lg:pl-4 ${
          step === "chapters" ? "" : "max-lg:hidden"
        }`}
      >
        <h3 className="mb-2 font-semibold lg:text-sm lg:text-fg-muted">
          {chosen ? bookName(chosen, language) : t("bible.picker.noBook")}
        </h3>
        <div className="grid grid-cols-5 content-start gap-1 overflow-y-auto sm:grid-cols-10">
          {chosen &&
            Array.from({ length: count }, (_, index) => index + 1).map((chapter) => {
              const isCurrent = chosen.id === currentBookId && chapter === currentChapter;
              const shared = {
                "data-slot": `c:${chapter}`,
                tabIndex: chapter === chapterStop ? 0 : -1,
                "aria-label": t("bible.picker.chapterLink", {
                  book: bookName(chosen, language),
                  chapter,
                }),
              };
              const look = `h-10 items-center justify-center rounded-md text-sm hover:bg-accent hover:text-accent-fg lg:h-8 ${
                isCurrent ? "bg-accent text-accent-fg" : "text-fg"
              }`;
              const ref = { bookId: chosen.id, chapter };
              return onChoose ? (
                <Button
                  key={chapter}
                  variant="inline"
                  {...shared}
                  aria-current={isCurrent ? "true" : undefined}
                  className={`inline-flex ${look}`}
                  onClick={() => {
                    onChoose(ref);
                    onClose?.(true);
                  }}
                >
                  {chapter}
                </Button>
              ) : (
                <Link
                  key={chapter}
                  to={chapterHref(ref)}
                  {...shared}
                  aria-current={isCurrent ? "page" : undefined}
                  onClick={() => onClose?.(true)}
                  className={`flex ${look}`}
                >
                  {chapter}
                </Link>
              );
            })}
        </div>
      </section>
    </>
  );

  return (
    // biome-ignore lint/a11y/noStaticElementInteractions: arrow keys and Esc of the popover as a whole
    <div
      ref={root}
      {...(popover ? { role: "dialog", "aria-label": t("bible.picker.label") } : {})}
      className={`flex min-h-0 flex-col bg-surface ${
        // the popover brings its own frame (full screen below 64rem, so none there)
        popover
          ? "book-picker-popover"
          : "overflow-hidden rounded-lg border border-border shadow-sm"
      }`}
      onKeyDown={onKeyDown}
    >
      <div className="flex items-center gap-2 border-b border-border px-4 py-2 lg:hidden">
        {step === "chapters" ? (
          <Button variant="ghost" size="sm" data-back="" onClick={backToBooks}>
            <Icon name="previous" size="md" />
            {t("bible.picker.back")}
          </Button>
        ) : (
          <h2 className="font-semibold">{t("bible.picker.label")}</h2>
        )}
        {popover && (
          <Button
            variant="ghost"
            size="sm"
            className="ml-auto"
            aria-label={t("bible.picker.close")}
            title={t("bible.picker.close")}
            onClick={() => onClose?.(true)}
          >
            <Icon name="close" size="md" />
          </Button>
        )}
      </div>
      <div className="flex min-h-0 flex-1 flex-col gap-3 overflow-y-auto p-4 lg:flex-row lg:gap-4 lg:overflow-hidden">
        {body}
      </div>
    </div>
  );
}
