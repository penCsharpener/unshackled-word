import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type ReactNode, useCallback, useEffect, useId, useMemo, useRef, useState } from "react";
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
import { bookName } from "@/lib/bible/books";
import type { BibleStructureBook } from "@/lib/bible/types";
import { printLayoutProblem } from "@/lib/printLayouts/api";
import { geometryOf } from "@/lib/printLayouts/editionPages";
import {
  draftFrom,
  draftFromContent,
  dropBreaksOutside,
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
  versesWithoutBreak,
  wordKeyOf,
} from "@/lib/printLayouts/page";
import { refreshPrintViews, useMyPrintProposals } from "@/lib/printLayouts/review";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { isTypingTarget, overlayOpen } from "@/lib/search/useSearchHotkey";
import { useStableCallbacks } from "@/lib/useStableCallbacks";
import { type EditorMark, EditorText } from "./editor/EditorText";
import { type PageFailure, pageFailure } from "./editor/messages";
import { PagePreview } from "./editor/PagePreview";
import { DecidedSuggestion, PendingSuggestion } from "./editor/PendingSuggestion";
import { buildPreview, rangeOf } from "./editor/preview";
import { StalePanel } from "./editor/StalePanel";
import { useEditorWords } from "./editor/useEditorWords";

export const printPagePath = (id: number, page: number) => `/edit/print-layouts/${id}/${page}`;

const MAX_EMPTY_LINES = 6;
/** The digit that chooses a tool: always the same one, also where a page has no second column or no next page. */
const TOOL_KEYS: Record<PageTool, string> = { 0: "1", 1: "2", next: "3", break: "4" };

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
  /** The way to the other pages: stays in reach with the tools. */
  nav?: ReactNode;
  books: readonly BibleStructureBook[];
  /** The page was opened by saving the one before: the text takes the focus. */
  focusText?: boolean;
  /** The first word of this page as the user just suggested it with the page before. */
  carried?: number;
}

/**
 * The page where a printed page is recorded (roadmap 0040.10f, 0040.11f): click the word where each column and the next
 * page begin, set paragraphs and the lines of a short page, and see the page as readers will.
 */
export function PrintPageEditor({
  layout,
  initial,
  nav,
  books,
  focusText,
  carried,
}: PrintPageEditorProps) {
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
  const [state, setState] = useState<EditorState>(() => {
    const opened = fresh(initial);
    if (carried === undefined) return opened;
    const draft = {
      ...opened.draft,
      columns: opened.draft.columns.map((key, i) => (i === 0 ? carried : key)),
    };
    return { ...opened, draft, tool: firstTool(initial, draft, hasNext) };
  });
  const { data, draft, tool } = state;
  const [emptyLines, setEmptyLines] = useState("0");
  const everyVerseHelp = useId();
  const [failure, setFailure] = useState<PageFailure>();
  const [stale, setStale] = useState<PrintPageData>();
  /** A draft that is stored elsewhere already (sent, loaded or carried over): leaving it loses nothing. */
  const [stored, setStored] = useState<PageDraft | undefined>(() =>
    carried === undefined ? undefined : state.draft,
  );
  /** The draft that was just sent. */
  const [sent, setSent] = useState<PageDraft>();
  /** The pending suggestion as it was loaded into the editor. */
  const [loaded, setLoaded] = useState<PageDraft>();
  /** A write is running: clicks would be lost with its answer, so none are taken. */
  const writing = useRef(false);
  const [confirmClear, setConfirmClear] = useState(false);
  const [pad, setPad] = useState(0);
  const [more, setMore] = useState({ before: 0, after: 0 });

  const dirty = stored !== draft && isDirty(data, draft);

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
  // what the editor may show besides the stored starts: the carried one and those of the waiting suggestion
  const [extra] = useState(() => {
    const waiting = initial.pending?.content;
    return [
      ...(carried === undefined ? [] : [carried]),
      ...(waiting?.columns ?? []).map(wordKeyOf),
      ...(waiting?.nextPage ? [wordKeyOf(waiting.nextPage)] : []),
    ];
  });
  const pageStart = initial.columns[0];
  const nextStart = initial.nextPage;
  const shownRange = useMemo(() => {
    if (!text) return undefined;
    // the window stays while the page is edited: it follows what was loaded, not the clicks
    const also = extra.map((key) => text.indexOf(key));
    const start = Math.min(pageStart ? text.indexOf(wordKeyOf(pageStart)) : 0, ...also);
    const end = Math.max(
      nextStart ? text.indexOf(wordKeyOf(nextStart)) : text.words.length,
      ...also,
    );
    const length = Math.max(end - start, 200);
    return {
      from: Math.max(0, start - 80 - more.before * length),
      to: Math.min(text.words.length, end + 200 + more.after * length),
    };
  }, [text, pageStart, nextStart, more, extra]);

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

  /** The words of the page are known, not estimated: only then can paragraphs be set for all of its verses. */
  const bounded =
    !!starts.columns[0] &&
    starts.columns[0].source !== "estimated" &&
    (!hasNext || (!!starts.next && starts.next.source !== "estimated"));
  const openVerses = useMemo(
    () =>
      tool === "break" && bounded && text
        ? versesWithoutBreak(text.words.slice(pageFrom, pageTo), draft.breaks)
        : [],
    [tool, bounded, text, pageFrom, pageTo, draft.breaks],
  );

  // ---- clicks ----
  const change = (make: (draft: PageDraft) => PageDraft, after: (tool: PageTool) => PageTool) => {
    if (writing.current) return;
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
          dropBreaksOutside(
            data,
            tool === "next"
              ? { ...d, next: key }
              : { ...d, columns: d.columns.map((old, i) => (i === tool ? key : old)) },
          ),
        (chosen) => toolAfter(chosen, perPage, hasNext),
      );
    },
    undo: () => {
      if (writing.current) return;
      setFailure(undefined);
      setState((current) => {
        const last = current.history[current.history.length - 1];
        return last ? { ...current, ...last, history: current.history.slice(0, -1) } : current;
      });
    },
  });

  // ---- writing ----
  const pageKey = printPageKey(layout.id, page, user?.userId ?? null);
  const failed = (error: unknown, fallback: string) => {
    const problem = printLayoutProblem(error);
    if (problem?.code === "stale" && problem.current) {
      // the answer of a refused write has no suggestion: the one that waits still does
      setStale({ ...problem.current, pending: data.pending });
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
  const done = () => {
    writing.current = false;
  };
  /** After a save or a suggestion that set the next page: on to it. */
  const leadOn = (next: number, suggested: boolean) => {
    unsaved.current = false;
    navigate(printPagePath(layout.id, page + 1), {
      state: { focusText: true, ...(suggested ? { start: next } : {}) },
    });
  };
  /** The page as the server has it now; the draft starts anew from it. */
  const show = (response: PrintPageData) => {
    setState((current) => ({ ...fresh(response), tool: current.tool }));
    setStored(undefined);
    setSent(undefined);
    setLoaded(undefined);
  };

  const save = useMutation({
    mutationFn: (value: { data: PrintPageData; draft: PageDraft }) =>
      printPageApi.save(layout.id, page, toPageRequest(value.data, value.draft)),
    onSuccess: (response, value) => {
      void refreshPrintViews(queryClient);
      const next = value.draft.next;
      if (isProposal(response)) {
        const { id, content, createdAt } = response.proposal;
        setState((current) => ({
          ...current,
          data: { ...current.data, pending: { id, content, createdAt, stale: false } },
        }));
        setStored(value.draft);
        setSent(value.draft);
        setLoaded(value.draft);
        toast.show(t("printPage.sent"));
        if (next !== null) leadOn(next, true);
        return;
      }
      queryClient.setQueryData(pageKey, response);
      // a user's write that changes nothing drops the waiting suggestion
      toast.show(t(maintainer ? "printPage.saved" : "printPage.unchanged", { page }));
      if (next !== null) leadOn(next, !maintainer);
      else show(response);
    },
    onError: (error) => failed(error, "printPage.saveFailed"),
    onSettled: done,
  });
  const clear = useMutation({
    mutationFn: () => printPageApi.clear(layout.id, page, data.updatedAt),
    onSuccess: (response) => {
      setConfirmClear(false);
      void refreshPrintViews(queryClient);
      queryClient.setQueryData(pageKey, response);
      setState(fresh(response));
      toast.show(t("printPage.cleared", { page }));
    },
    onError: (error) => {
      setConfirmClear(false);
      failed(error, "printPage.clearFailed");
    },
    onSettled: done,
  });
  const withdraw = useMutation({
    mutationFn: async (current: PrintPageData) => {
      // sending the page as it stands drops the suggestion
      const send = (at: PrintPageData) =>
        printPageApi.save(layout.id, page, toPageRequest(at, draftFrom(at, perPage)));
      let response: Awaited<ReturnType<typeof send>>;
      try {
        response = await send(current);
      } catch (error) {
        const problem = printLayoutProblem(error);
        if (problem?.code !== "stale" || !problem.current) throw error;
        response = await send(problem.current);
      }
      if (isProposal(response)) throw new Error("not withdrawn");
      return response;
    },
    onSuccess: (response) => {
      void refreshPrintViews(queryClient);
      queryClient.setQueryData(pageKey, response);
      // what the user typed on their own stays
      if (draft === stored || !dirty) {
        show(response);
        setState(fresh(response));
      } else {
        setState((current) => ({ ...current, data: response }));
        setLoaded(undefined);
      }
      toast.show(t("printPage.withdrawn"));
    },
    onError: (error) => failed(error, "printPage.withdrawFailed"),
    onSettled: done,
  });
  const busy = save.isPending || clear.isPending || withdraw.isPending;
  // an outdated suggestion may be sent again unchanged, on top of the page as it is now
  const resend = !!data.pending?.stale && draft === loaded;
  const canSave = (dirty || resend) && !busy && !stale;
  const submit = () => {
    if (!canSave || writing.current) return;
    writing.current = true;
    setFailure(undefined);
    save.mutate({ data, draft });
  };
  const loadPending = () => {
    if (!data.pending || writing.current) return;
    const next = draftFromContent(data.pending.content, perPage);
    change(
      () => next,
      (kept) => kept,
    );
    setStored(next);
    setLoaded(next);
    setSent(undefined);
  };
  const mine = useMyPrintProposals(!maintainer);
  const latest = mine.data?.find(
    (p) => p.printLayoutId === layout.id && p.page === page && p.state !== "superseded",
  );
  const decided =
    !data.pending && (latest?.state === "accepted" || latest?.state === "rejected")
      ? latest
      : undefined;

  const tools: PageTool[] = [
    0,
    ...(perPage === 2 ? [1 as const] : []),
    ...(hasNext ? ["next" as const] : []),
    "break",
  ];
  const choose = (value: PageTool) => setState((current) => ({ ...current, tool: value }));

  const keys = useStableCallbacks({
    down: (event: KeyboardEvent) => {
      if (event.altKey) return;
      if (!(event.ctrlKey || event.metaKey)) {
        const value = tools.find((v) => TOOL_KEYS[v] === event.key);
        // a digit in a field or a list of choices belongs to it
        if (value === undefined || busy || isTypingTarget(event.target)) return;
        if (overlayOpen()) return;
        event.preventDefault();
        choose(value);
        return;
      }
      if (event.shiftKey) return;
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
  const geometry = useMemo(() => geometryOf(layout), [layout]);
  const typedLines = Number(draft.lineCount);
  const lines =
    Number.isInteger(typedLines) && typedLines >= 1 && typedLines <= layout.linesPerColumn
      ? typedLines
      : layout.linesPerColumn;
  const preview = useMemo(() => {
    if (!text || font.status !== "ready") return undefined;
    return buildPreview(text, books, layout, geometry, page, {
      ...startsOf(data, draft),
      breaks: draft.breaks,
      lines,
    });
  }, [text, font.status, data, draft, lines, books, layout, geometry, page]);
  const range = preview && text ? rangeOf(text, preview.from, preview.to, chapterName) : "";
  const overflow = Math.max(0, ...(preview?.page.columns.map((c) => c.overflow ?? 0) ?? []));

  const describe = (start: EffectiveStart | undefined) => {
    if (!start) return t("printPage.missing");
    const flags = [
      start.source === "estimated" ? t("printPage.estimated") : "",
      start.check ? t("printPage.check") : "",
    ].filter(Boolean);
    return `${wordName(start.key)}${flags.length ? ` · ${flags.join(" · ")}` : ""}`;
  };
  const breakList = [...draft.breaks].sort(([a], [b]) => a - b);
  const messageOf = (field: PageFailure["field"]) =>
    failure?.field === field ? failure.message : "";

  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-muted">{t("printPage.intro")}</p>
      {/* stays below the header while the words are clicked */}
      <div className="print-editor-bar flex flex-col gap-2">
        {nav}
        <fieldset
          aria-label={t("printPage.tools")}
          className="grid grid-cols-2 gap-2 lg:grid-flow-col lg:grid-cols-none lg:auto-cols-fr"
        >
          {tools.map((value) => (
            <Button
              key={value}
              size="sm"
              aria-pressed={tool === value}
              aria-keyshortcuts={TOOL_KEYS[value]}
              disabled={busy}
              data-invalid={failure?.field === "tools" && failure.tool === value ? "" : undefined}
              className="min-w-0 flex-col items-start! text-left data-invalid:border-accent"
              onClick={() => choose(value)}
            >
              <span className="flex w-full items-start justify-between gap-2">
                <span className="min-w-0 whitespace-normal font-semibold">{toolName(value)}</span>
                <span aria-hidden="true" className="pointer-coarse:hidden">
                  <kbd className="rounded-sm border border-border px-1 text-xs font-normal text-fg-muted">
                    {TOOL_KEYS[value]}
                  </kbd>
                </span>
              </span>
              <span className="line-clamp-2 max-w-full whitespace-normal break-words text-xs text-fg-muted">
                {value === "break"
                  ? t("printPage.paragraphs", { count: draft.breaks.size })
                  : describe(value === "next" ? starts.next : starts.columns[value])}
              </span>
            </Button>
          ))}
        </fieldset>
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p role="status" className="text-sm font-semibold">
            {busy ? t("printPage.writing") : t("printPage.nowSetting", { tool: toolName(tool) })}
          </p>
          {tool === "break" && (
            <div className="flex flex-wrap items-center gap-2">
              <Select
                label={t("printPage.emptyLines")}
                value={emptyLines}
                onChange={setEmptyLines}
                options={EMPTY_LINE_OPTIONS}
              />
              <Button
                size="sm"
                disabled={busy || openVerses.length === 0}
                aria-describedby={everyVerseHelp}
                onClick={() =>
                  change(
                    (d) => {
                      const breaks = new Map(d.breaks);
                      for (const key of openVerses) breaks.set(key, Number(emptyLines));
                      return { ...d, breaks };
                    },
                    (kept) => kept,
                  )
                }
              >
                {t("printPage.everyVerse")}
              </Button>
            </div>
          )}
          <div className="ml-auto flex flex-wrap items-center gap-2">
            <Button variant="primary" size="sm" disabled={!canSave} onClick={submit}>
              {maintainer ? t("printPage.save") : t("printPage.send")}
            </Button>
            <Button size="sm" disabled={state.history.length === 0 || busy} onClick={actions.undo}>
              {t("printPage.undo")}
            </Button>
          </div>
        </div>
        {tool === "break" && (
          <p id={everyVerseHelp} className="text-sm text-fg-muted">
            {t(bounded ? "printPage.everyVerseHelp" : "printPage.everyVerseBlocked")}
          </p>
        )}
        <FormError message={messageOf("tools")} />
        <FormError message={messageOf("form") || messageOf("page")} />
      </div>

      <div className="print-editor">
        <div
          aria-busy={busy}
          className="print-editor-text flex min-w-0 flex-col gap-2 aria-busy:opacity-60"
        >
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
                show(stale);
                setState(fresh(stale));
                setStale(undefined);
                setFailure(undefined);
              }}
              onKeep={() => {
                setState((current) => ({
                  data: stale,
                  draft: rebaseDraft(current.data, stale, current.draft),
                  tool: current.tool,
                  history: [],
                }));
                setStored(undefined);
                setSent(undefined);
                setLoaded(undefined);
                setStale(undefined);
                setFailure(undefined);
              }}
            />
          )}
          {!maintainer && data.pending && (
            <PendingSuggestion
              pending={data.pending}
              loaded={draft === loaded}
              busy={busy || !!stale}
              onLoad={loadPending}
              onWithdraw={() => {
                if (writing.current) return;
                writing.current = true;
                setFailure(undefined);
                withdraw.mutate(data);
              }}
            />
          )}
          {decided && <DecidedSuggestion proposal={decided} />}
          {overflow > 0 && (
            <p role="alert" className="text-sm font-semibold text-accent">
              {t("printPage.tooLong", { count: overflow })} {t("printPage.tooLongHint")}
            </p>
          )}
          {sent && sent === draft && (
            <p role="status" className="text-sm">
              {t("printPage.sentNote")}
            </p>
          )}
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
              readOnly={busy}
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
      </div>

      <Dialog
        open={confirmClear}
        onClose={() => setConfirmClear(false)}
        dismissible={!clear.isPending}
        title={t("printPage.clearTitle", { page })}
        footer={
          <>
            <Button
              variant="primary"
              disabled={clear.isPending}
              onClick={() => {
                writing.current = true;
                clear.mutate();
              }}
            >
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
