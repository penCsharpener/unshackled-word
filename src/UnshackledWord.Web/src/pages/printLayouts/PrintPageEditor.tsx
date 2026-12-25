import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useBlocker, useNavigate } from "react-router";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { Icon } from "@/components/Icon";
import { Select } from "@/components/Select";
import { TextField } from "@/components/TextField";
import { useToast } from "@/components/Toast";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";
import { useBookFont } from "@/lib/bible/bookFont";
import { type BookGeometry, type BookPageLayout, layoutColumns } from "@/lib/bible/bookLayout";
import { measureBookText } from "@/lib/bible/bookMeasure";
import { bookName } from "@/lib/bible/books";
import type { BibleStructureBook } from "@/lib/bible/types";
import { printLayoutProblem } from "@/lib/printLayouts/api";
import { isLeftPage } from "@/lib/printLayouts/editionPages";
import {
  draftFrom,
  type EffectiveStart,
  firstTool,
  isDirty,
  isProposal,
  isRecorded,
  type PageDraft,
  type PageTool,
  type PrintPageData,
  printPageApi,
  printPageKey,
  rebaseDraft,
  startsOf,
  toolAfter,
  toPageRequest,
  wordKeyOf,
} from "@/lib/printLayouts/page";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { type EditorMark, EditorText } from "./editor/EditorText";
import { type PageFailure, pageFailure } from "./editor/messages";
import { PagePreview } from "./editor/PagePreview";
import { StalePanel } from "./editor/StalePanel";
import { useEditorWords } from "./editor/useEditorWords";

export const printPagePath = (id: number, page: number) => `/edit/print-layouts/${id}/${page}`;

const MAX_EMPTY_LINES = 6;
const EMPTY_LINE_OPTIONS = Array.from({ length: MAX_EMPTY_LINES + 1 }, (_, i) => ({
  value: String(i),
  label: String(i),
}));

interface EditorState {
  /** The page as last read from the server: what the draft is compared with. */
  data: PrintPageData;
  draft: PageDraft;
  tool: PageTool;
  history: readonly { draft: PageDraft; tool: PageTool }[];
}

export interface PrintPageEditorProps {
  layout: PrintLayout;
  /** The page when it was opened; a new page needs a new editor (`key`). */
  initial: PrintPageData;
  books: readonly BibleStructureBook[];
  /** The page was opened by saving the one before: the text takes the focus. */
  focusText?: boolean;
}

/**
 * The page where a printed page is recorded (roadmap 0040.10f, 0040.11f): click the word where each column and the next
 * page begin, set paragraphs and the lines of a short page, and see the page as readers will.
 */
export function PrintPageEditor({ layout, initial, books, focusText }: PrintPageEditorProps) {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const maintainer = hasWriteRole(user);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const toast = useToast();
  const perPage = layout.columnsPerPage === 1 ? 1 : 2;
  const page = initial.page;
  const hasNext = page < layout.lastPage;

  const fresh = useCallback(
    (data: PrintPageData): EditorState => {
      const draft = draftFrom(data, perPage);
      return { data, draft, tool: firstTool(data, draft, hasNext), history: [] };
    },
    [perPage, hasNext],
  );
  const [state, setState] = useState(() => fresh(initial));
  const { data, draft, tool } = state;
  const [emptyLines, setEmptyLines] = useState("0");
  const [failure, setFailure] = useState<PageFailure>();
  const [stale, setStale] = useState<PrintPageData>();
  /** The draft that was sent as a suggestion: nothing is unsaved while it stands. */
  const [sent, setSent] = useState<PageDraft>();
  const [confirmClear, setConfirmClear] = useState(false);
  const [pad, setPad] = useState(0);
  const [more, setMore] = useState({ before: 0, after: 0 });

  const dirty = sent !== draft && isDirty(data, draft);

  // unsaved clicks: warn on leaving, also on closing the tab
  const unsaved = useRef(dirty);
  unsaved.current = dirty;
  const blocker = useBlocker(
    ({ currentLocation, nextLocation }) =>
      unsaved.current && currentLocation.pathname !== nextLocation.pathname,
  );
  useEffect(() => {
    if (blocker.state !== "blocked") return;
    if (window.confirm(t("printPage.leave"))) blocker.proceed();
    else blocker.reset();
  }, [blocker, t]);
  useEffect(() => {
    if (!dirty) return;
    const handler = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [dirty]);

  const { text, isError, retry, moreBefore, moreAfter } = useEditorWords(initial, books, pad);
  const font = useBookFont();

  const nameOfBook = useCallback(
    (id: number) => {
      const book = books.find((b) => b.id === id);
      return book ? bookName(book, i18n.language) : "";
    },
    [books, i18n.language],
  );
  const chapterName = useCallback(
    (book: number, chapter: number) => `${nameOfBook(book)} ${chapter}`,
    [nameOfBook],
  );
  const referenceOf = (key: number) => {
    const word = text?.words[text.indexOf(key)];
    return word ? `${chapterName(word.book ?? 0, word.chapter)},${word.verse}` : "";
  };
  const wordName = (key: number) => {
    const word = text?.words[text.indexOf(key)];
    return word ? `„${word.text}“ (${referenceOf(key)})` : "";
  };
  const columnName = (column: number) =>
    perPage === 1
      ? t("printPage.tool.column")
      : t(column === 1 ? "printPage.tool.left" : "printPage.tool.right");
  const toolName = (value: PageTool) =>
    value === "next"
      ? t("printPage.tool.next")
      : value === "break"
        ? t("printPage.tool.break")
        : columnName(value + 1);

  const starts = startsOf(data, draft);

  // ---- the text ----
  const pageStart = initial.columns[0];
  const nextStart = initial.nextPage;
  const shownRange = useMemo(() => {
    if (!text) return undefined;
    // the window stays while the page is edited: it follows what was loaded, not the clicks
    const start = pageStart ? text.indexOf(wordKeyOf(pageStart)) : 0;
    const end = nextStart ? text.indexOf(wordKeyOf(nextStart)) : text.words.length;
    const length = Math.max(end - start, 200);
    return {
      from: Math.max(0, start - 80 - more.before * length),
      to: Math.min(text.words.length, end + 200 + more.after * length),
    };
  }, [text, pageStart, nextStart, more]);

  const pageFromKey = starts.columns[0]?.key;
  const pageToKey = starts.next?.key;
  const pageFrom = text && pageFromKey !== undefined ? text.indexOf(pageFromKey) : 0;
  const pageTo = text
    ? pageToKey === undefined
      ? text.words.length
      : Math.max(pageFrom, text.indexOf(pageToKey))
    : 0;

  const marks = useMemo(() => {
    const found = new Map<number, EditorMark>();
    const add = (key: number, label: string, estimated: boolean) => {
      const before = found.get(key);
      found.set(key, {
        text: before ? `${before.text} · ${label}` : label,
        estimated: estimated && (before?.estimated ?? true),
      });
    };
    const now = startsOf(data, draft);
    now.columns.forEach((start, column) => {
      if (!start) return;
      const label =
        perPage === 1
          ? t("printPage.mark.page", { page })
          : t(column === 0 ? "printPage.mark.left" : "printPage.mark.right", { page });
      add(start.key, label, start.source === "estimated");
    });
    if (now.next) {
      add(
        now.next.key,
        t("printPage.mark.page", { page: page + 1 }),
        now.next.source === "estimated",
      );
    }
    for (const [key, lines] of draft.breaks) add(key, t("printPage.mark.break", { lines }), false);
    return found;
  }, [data, draft, perPage, page, t]);

  // ---- clicks ----
  const change = (make: (draft: PageDraft) => PageDraft, after: (tool: PageTool) => PageTool) => {
    setFailure(undefined);
    setState((current) => ({
      ...current,
      draft: make(current.draft),
      tool: after(current.tool),
      history: [...current.history, { draft: current.draft, tool: current.tool }],
    }));
  };
  const actions = useStableCallbacks({
    pick: (key: number) => {
      if (tool === "break") {
        change(
          (d) => {
            const breaks = new Map(d.breaks);
            if (!breaks.delete(key)) breaks.set(key, Number(emptyLines));
            return { ...d, breaks };
          },
          (kept) => kept,
        );
        return;
      }
      change(
        (d) =>
          tool === "next"
            ? { ...d, next: key }
            : { ...d, columns: d.columns.map((old, i) => (i === tool ? key : old)) },
        (chosen) => toolAfter(chosen, perPage, hasNext),
      );
    },
    undo: () => {
      setFailure(undefined);
      setState((current) => {
        const last = current.history[current.history.length - 1];
        return last ? { ...current, ...last, history: current.history.slice(0, -1) } : current;
      });
    },
  });

  // ---- writing ----
  const refreshOthers = () => {
    // the book view asks for the column starts again; the progress of the edition changed
    queryClient.removeQueries({ queryKey: ["printLayouts", "columns", layout.id] });
    void queryClient.invalidateQueries({ queryKey: ["printLayouts", "list"] });
    void queryClient.invalidateQueries({ queryKey: ["printLayouts", "detail", layout.id] });
  };
  const failed = (error: unknown, fallback: string) => {
    const problem = printLayoutProblem(error);
    if (problem?.code === "stale" && problem.current) {
      setStale(problem.current);
      return;
    }
    setFailure(
      pageFailure(
        t,
        error,
        problem,
        {
          page,
          firstPage: layout.firstPage,
          lastPage: layout.lastPage,
          columns: perPage,
          lines: layout.linesPerColumn,
          breaks: [...draft.breaks.keys()],
          wordName,
          columnName,
        },
        fallback,
      ),
    );
  };

  const save = useMutation({
    mutationFn: (value: { data: PrintPageData; draft: PageDraft }) =>
      printPageApi.save(layout.id, page, toPageRequest(value.data, value.draft)),
    onSuccess: (response, value) => {
      if (isProposal(response)) {
        setSent(value.draft);
        toast.show(t("printPage.sent"));
        return;
      }
      refreshOthers();
      queryClient.setQueryData(printPageKey(layout.id, page, user?.userId ?? null), response);
      toast.show(t("printPage.saved", { page }));
      if (value.draft.next !== null) {
        unsaved.current = false;
        navigate(printPagePath(layout.id, page + 1), { state: { focusText: true } });
      } else {
        setState((current) => ({ ...fresh(response), tool: current.tool }));
      }
    },
    onError: (error) => failed(error, "printPage.saveFailed"),
  });
  const clear = useMutation({
    mutationFn: () => printPageApi.clear(layout.id, page, data.updatedAt),
    onSuccess: (response) => {
      setConfirmClear(false);
      refreshOthers();
      queryClient.setQueryData(printPageKey(layout.id, page, user?.userId ?? null), response);
      setState(fresh(response));
      toast.show(t("printPage.cleared", { page }));
    },
    onError: (error) => {
      setConfirmClear(false);
      failed(error, "printPage.clearFailed");
    },
  });
  const busy = save.isPending || clear.isPending;
  const canSave = dirty && !busy && !stale;
  const submit = () => {
    if (!canSave) return;
    setFailure(undefined);
    save.mutate({ data, draft });
  };

  const keys = useStableCallbacks({
    down: (event: KeyboardEvent) => {
      if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey) return;
      const typing = event.target instanceof Element && event.target.closest("input, textarea");
      if (event.key === "s") {
        event.preventDefault();
        submit();
      } else if (event.key === "z" && !typing) {
        event.preventDefault();
        actions.undo();
      }
    },
  });
  useEffect(() => {
    window.addEventListener("keydown", keys.down);
    return () => window.removeEventListener("keydown", keys.down);
  }, [keys]);

  // ---- the preview ----
  const geometry = useMemo<BookGeometry>(
    () => ({
      columns: perPage,
      linesPerColumn: layout.linesPerColumn,
      columnWidth: layout.columnWidthEm,
      versePerLine: layout.versePerLine,
    }),
    [perPage, layout.linesPerColumn, layout.columnWidthEm, layout.versePerLine],
  );
  const typedLines = Number(draft.lineCount);
  const lines =
    Number.isInteger(typedLines) && typedLines >= 1 && typedLines <= layout.linesPerColumn
      ? typedLines
      : layout.linesPerColumn;
  const preview = useMemo(() => {
    if (!text || font.status !== "ready") return undefined;
    const now = startsOf(data, draft);
    const end = now.next ? text.indexOf(now.next.key) : text.words.length;
    const at: number[] = [];
    now.columns.forEach((start, column) => {
      const previous = at[column - 1] ?? 0;
      let index = start ? text.indexOf(start.key) : previous;
      // a computed start that a click has overtaken: share what is left
      if (column > 0 && index < previous) index = previous + Math.round((end - previous) / 2);
      at.push(index);
    });
    const from = at[0] ?? 0;
    const to = Math.max(from, end);
    const columns = at.map((start, i) => ({
      start: Math.min(start, to),
      end: Math.min(at[i + 1] ?? to, to),
      lines,
    }));
    const titles = new Map<number, string>();
    text.words.forEach((word, index) => {
      if (text.words[index - 1]?.book !== word.book) {
        // the printed book is German, whatever the language of the interface
        titles.set(index, books.find((b) => b.id === word.book)?.nameDe ?? "");
      }
    });
    const breaks = new Map<number, number>();
    for (const [key, gap] of draft.breaks) {
      const index = text.indexOf(key);
      if (index >= from && index < to) breaks.set(index, gap);
    }
    const laid = layoutColumns({
      words: text.words,
      titles,
      geometry,
      measure: measureBookText,
      breaks,
      pages: [
        {
          number: page,
          side: isLeftPage(page, layout.evenPagesLeft) ? "left" : "right",
          estimated: false,
          columns,
        },
      ],
    })[0] as BookPageLayout;
    return {
      page: laid,
      from,
      to,
      estimated: now.columns.map((start) => start?.source === "estimated"),
    };
  }, [text, font.status, data, draft, lines, books, geometry, page, layout.evenPagesLeft]);
  const rangeWords = preview && text && [text.words[preview.from], text.words[preview.to - 1]];
  const range =
    rangeWords?.[0] && rangeWords[1]
      ? `${chapterName(rangeWords[0].book ?? 0, rangeWords[0].chapter)},${rangeWords[0].verse} – ${chapterName(rangeWords[1].book ?? 0, rangeWords[1].chapter)},${rangeWords[1].verse}`
      : "";
  const overflow = Math.max(0, ...(preview?.page.columns.map((c) => c.overflow ?? 0) ?? []));

  const describe = (start: EffectiveStart | undefined) => {
    if (!start) return t("printPage.missing");
    const flags = [
      start.source === "estimated" ? t("printPage.estimated") : "",
      start.check ? t("printPage.check") : "",
    ].filter(Boolean);
    return `${wordName(start.key)}${flags.length ? ` · ${flags.join(" · ")}` : ""}`;
  };
  const tools: PageTool[] = [
    0,
    ...(perPage === 2 ? [1 as const] : []),
    ...(hasNext ? ["next" as const] : []),
    "break",
  ];
  const breakList = [...draft.breaks].sort(([a], [b]) => a - b);
  const messageOf = (field: PageFailure["field"]) =>
    failure?.field === field ? failure.message : "";

  return (
    <div className="print-editor">
      <div className="print-editor-tools flex flex-col gap-2">
        <p className="text-sm text-fg-muted">{t("printPage.intro")}</p>
        <fieldset
          aria-label={t("printPage.tools")}
          className="grid grid-cols-2 gap-2 lg:grid-cols-1"
        >
          {tools.map((value) => (
            <Button
              key={value}
              size="sm"
              aria-pressed={tool === value}
              data-invalid={failure?.field === "tools" && failure.tool === value ? "" : undefined}
              className="min-w-0 flex-col items-start! text-left data-invalid:border-accent"
              onClick={() => setState((current) => ({ ...current, tool: value }))}
            >
              <span className="font-semibold">{toolName(value)}</span>
              <span className="max-w-full break-words text-xs text-fg-muted">
                {value === "break"
                  ? t("printPage.paragraphs", { count: draft.breaks.size })
                  : describe(value === "next" ? starts.next : starts.columns[value])}
              </span>
            </Button>
          ))}
        </fieldset>
        {tool === "break" && (
          <Select
            label={t("printPage.emptyLines")}
            value={emptyLines}
            onChange={setEmptyLines}
            options={EMPTY_LINE_OPTIONS}
          />
        )}
        <FormError message={messageOf("tools")} />
      </div>

      <div className="print-editor-text flex min-w-0 flex-col gap-2">
        <p role="status" className="text-sm font-semibold">
          {t("printPage.nowSetting", { tool: toolName(tool) })}
        </p>
        {isError && (
          <div role="alert" className="flex flex-wrap items-center gap-3 text-sm">
            <p>{t("bible.chapter.error")}</p>
            <Button size="sm" onClick={retry}>
              {t("bible.retry")}
            </Button>
          </div>
        )}
        {text && shownRange ? (
          <>
            {(shownRange.from > 0 || moreBefore) && (
              <Button
                size="sm"
                variant="ghost"
                onClick={() => {
                  if (shownRange.from === 0) setPad((n) => n + 1);
                  setMore((m) => ({ ...m, before: m.before + 1 }));
                }}
              >
                {t("printPage.moreBefore")}
              </Button>
            )}
            <EditorText
              words={text.words}
              from={shownRange.from}
              to={shownRange.to}
              pageFrom={pageFrom}
              pageTo={pageTo}
              marks={marks}
              refused={failure?.word}
              label={t("printPage.text")}
              chapterName={chapterName}
              onPick={actions.pick}
              autoFocus={focusText}
            />
            {(shownRange.to < text.words.length || moreAfter) && (
              <Button
                size="sm"
                variant="ghost"
                onClick={() => {
                  if (shownRange.to === text.words.length) setPad((n) => n + 1);
                  setMore((m) => ({ ...m, after: m.after + 1 }));
                }}
              >
                {t("printPage.moreAfter")}
              </Button>
            )}
          </>
        ) : (
          !isError && <p className="text-sm text-fg-muted">{t("printPage.loading")}</p>
        )}
      </div>

      <div className="print-editor-rest flex min-w-0 flex-col gap-3">
        {stale && (
          <StalePanel
            current={stale}
            wordName={wordName}
            columnName={columnName}
            onLoad={() => {
              setState(fresh(stale));
              setStale(undefined);
              setSent(undefined);
              setFailure(undefined);
            }}
            onKeep={() => {
              setState((current) => ({
                data: stale,
                draft: rebaseDraft(current.data, stale, current.draft),
                tool: current.tool,
                history: [],
              }));
              setStale(undefined);
              setSent(undefined);
              setFailure(undefined);
            }}
          />
        )}
        {overflow > 0 && (
          <p role="alert" className="text-sm font-semibold text-accent">
            {t("printPage.tooLong", { count: overflow })} {t("printPage.tooLongHint")}
          </p>
        )}
        <div className="flex flex-wrap gap-2">
          <Button variant="primary" disabled={!canSave} onClick={submit}>
            {maintainer ? t("printPage.save") : t("printPage.send")}
          </Button>
          <Button disabled={state.history.length === 0 || busy} onClick={actions.undo}>
            {t("printPage.undo")}
          </Button>
        </div>
        <FormError message={messageOf("form") || messageOf("page")} />
        {sent && sent === draft && (
          <p role="status" className="text-sm">
            {t("printPage.sentNote")}
          </p>
        )}
        {data.pending && !sent && <p className="text-sm">{t("printPage.pending")}</p>}
        <div className="flex flex-col gap-1">
          <TextField
            label={t("printPage.lineCount")}
            value={draft.lineCount}
            onChange={(value) =>
              change(
                (d) => ({ ...d, lineCount: value }),
                (kept) => kept,
              )
            }
            inputMode="numeric"
            required={false}
            size="sm"
            placeholder={String(layout.linesPerColumn)}
            invalid={failure?.field === "lines"}
          />
          <p className="text-xs text-fg-muted">{t("printPage.lineCountHelp")}</p>
          <FormError message={messageOf("lines")} />
        </div>
        <FormError message={messageOf("breaks")} />
        {breakList.length > 0 && (
          <div className="flex flex-col gap-1">
            <h2 className="text-sm font-semibold">{t("printPage.paragraphList")}</h2>
            <ul className="flex flex-col gap-1">
              {breakList.map(([key, gap]) => (
                <li key={key} className="flex flex-wrap items-center gap-2 text-sm">
                  <span className={failure?.word === key ? "font-semibold text-accent" : ""}>
                    {wordName(key)}
                  </span>
                  <Select
                    label={t("printPage.emptyLinesOf", { word: wordName(key) })}
                    labelHidden
                    value={String(gap)}
                    options={EMPTY_LINE_OPTIONS}
                    onChange={(value) =>
                      change(
                        (d) => ({ ...d, breaks: new Map(d.breaks).set(key, Number(value)) }),
                        (kept) => kept,
                      )
                    }
                  />
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label={t("printPage.removeParagraph", { word: wordName(key) })}
                    title={t("printPage.removeParagraph", { word: wordName(key) })}
                    onClick={() =>
                      change(
                        (d) => {
                          const breaks = new Map(d.breaks);
                          breaks.delete(key);
                          return { ...d, breaks };
                        },
                        (kept) => kept,
                      )
                    }
                  >
                    <Icon name="bin" />
                  </Button>
                </li>
              ))}
            </ul>
          </div>
        )}
        {maintainer && isRecorded(data) && (
          <Button
            size="sm"
            className="self-start"
            disabled={busy || !!stale}
            onClick={() => setConfirmClear(true)}
          >
            {t("printPage.clear")}
          </Button>
        )}
      </div>

      <div className="print-editor-preview min-w-0">
        {preview ? (
          <PagePreview
            page={preview.page}
            geometry={geometry}
            range={range}
            lines={lines}
            estimated={preview.estimated}
          />
        ) : font.status === "error" ? (
          <div role="alert" className="flex flex-wrap items-center gap-3 text-sm">
            <p>{t("bible.book.fontError")}</p>
            <Button size="sm" onClick={font.retry}>
              {t("bible.retry")}
            </Button>
          </div>
        ) : null}
      </div>

      <Dialog
        open={confirmClear}
        onClose={() => setConfirmClear(false)}
        dismissible={!clear.isPending}
        title={t("printPage.clearTitle", { page })}
        footer={
          <>
            <Button variant="primary" disabled={clear.isPending} onClick={() => clear.mutate()}>
              {t("printPage.clearConfirm")}
            </Button>
            <Button disabled={clear.isPending} onClick={() => setConfirmClear(false)}>
              {t("printLayouts.cancel")}
            </Button>
          </>
        }
      >
        <p>{t("printPage.clearText", { page })}</p>
        {dirty && <p>{t("printPage.clearUnsaved")}</p>}
      </Dialog>
    </div>
  );
}
