import { memo, type ReactNode, useCallback, useMemo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { StatusBadge } from "@/components/StatusBadge";
import { useBookFont } from "@/lib/bible/bookFont";
import { bookName } from "@/lib/bible/books";
import type { BibleStructureBook } from "@/lib/bible/types";
import { formatStamp } from "@/lib/format";
import { geometryOf } from "@/lib/printLayouts/editionPages";
import { type PrintPageData, wordKeyOf, wordOfKey } from "@/lib/printLayouts/page";
import { usePrintLayout } from "@/lib/printLayouts/queries";
import type { ReviewPageItem } from "@/lib/printLayouts/review";
import type { PrintLayout } from "@/lib/printLayouts/types";
import { pageFailure } from "../editor/messages";
import { PagePreview } from "../editor/PagePreview";
import { buildPreview, rangeOf, stateOfData } from "../editor/preview";
import { useEditorWords } from "../editor/useEditorWords";
import { printPagePath } from "../PrintPageEditor";
import { changesOf, type PageChange } from "./changes";

export interface PageSuggestionProps {
  item: ReviewPageItem;
  books: readonly BibleStructureBook[];
  busy: boolean;
  /** Stable. */
  onAccept: (item: ReviewPageItem) => void;
  /** Stable. */
  onReject: (item: ReviewPageItem) => void;
}

/** One waiting page suggestion: what it changes, in words and as two pages side by side. */
export const PageSuggestion = memo(function PageSuggestion({
  item,
  books,
  busy,
  onAccept,
  onReject,
}: PageSuggestionProps) {
  const { t, i18n } = useTranslation();
  const layout = usePrintLayout(item.printLayoutId);
  const blocked = item.printLayoutState !== "active";
  return (
    <li
      data-proposal-id={item.id}
      className="flex min-w-0 flex-col gap-3 rounded-lg border border-border bg-surface p-3 text-sm"
    >
      <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
        <h3 className="max-w-full break-words text-base font-semibold">
          <Link to={`/print-layouts/${item.printLayoutId}`} className="text-accent underline">
            {item.printLayoutName}
          </Link>
          {", "}
          <Link to={printPagePath(item.printLayoutId, item.page)} className="text-accent underline">
            {t("printReview.pageOf", { page: item.page })}
          </Link>
        </h3>
        <span className="text-fg-muted">
          {t("printReview.by", { author: item.authorDisplayName })}
        </span>
        <span className="text-fg-muted">{formatStamp(item.createdAt, i18n.language)}</span>
      </div>
      {item.stale && (
        <p className="flex flex-wrap items-center gap-2">
          <StatusBadge tone="warning">{t("printReview.stale")}</StatusBadge>
        </p>
      )}
      {blocked && <p className="font-semibold">{t("printReview.notAccepted")}</p>}
      {layout.isError && <FormError message={t("printReview.loadError")} />}
      {layout.data && <Comparison item={item} layout={layout.data} books={books} />}
      <div className="flex flex-wrap gap-2">
        <Button
          variant="primary"
          size="sm"
          disabled={busy || blocked || !!item.problem}
          onClick={() => onAccept(item)}
        >
          {t("printReview.accept")}
        </Button>
        <Button size="sm" disabled={busy} onClick={() => onReject(item)}>
          {t("printReview.reject")}
        </Button>
      </div>
    </li>
  );
});

function Comparison({
  item,
  layout,
  books,
}: {
  item: ReviewPageItem;
  layout: PrintLayout;
  books: readonly BibleStructureBook[];
}) {
  const { t, i18n } = useTranslation();
  const perPage = layout.columnsPerPage === 1 ? 1 : 2;
  // the text around both states
  const around = useMemo<PrintPageData>(() => {
    const other = item.proposed;
    if (!other) return item.current;
    return {
      ...item.current,
      columns: [...item.current.columns, ...other.columns],
      nextPage: other.nextPage ?? item.current.nextPage,
    };
  }, [item]);
  const { text, isError, retry } = useEditorWords(around, books, 0);
  const font = useBookFont();
  const geometry = useMemo(() => geometryOf(layout), [layout]);

  const chapterName = useCallback(
    (id: number, chapter: number) => {
      const book = books.find((b) => b.id === id);
      return `${book ? bookName(book, i18n.language) : ""} ${chapter}`;
    },
    [books, i18n.language],
  );
  const wordName = (key: number) => {
    const { hebRefId, position } = wordOfKey(key);
    const found = text?.words[text.indexOf(key)];
    const exact = found && found.hebRefId === hebRefId && found.position === position;
    const chapter = Math.floor(hebRefId / 1000) % 1000;
    const reference = `${chapterName(Math.floor(hebRefId / 1_000_000), chapter)},${hebRefId % 1000}`;
    return `${exact ? `„${found.text}“` : t("printReview.wordAt", { position })} (${reference})`;
  };
  const columnName = (column: number) =>
    perPage === 1
      ? t("printPage.tool.column")
      : t(column === 1 ? "printPage.tool.left" : "printPage.tool.right");
  const describe = (change: PageChange) => {
    if (change.kind === "lines") {
      return t("printReview.lines", {
        after: change.after ?? t("printReview.fullPage"),
        before: change.before ?? t("printReview.fullPage"),
      });
    }
    if (change.kind === "break") {
      const word = wordName(change.word);
      if (change.after === undefined) return t("printReview.breakRemoved", { word });
      return t(
        change.before === undefined ? "printReview.breakAdded" : "printReview.breakChanged",
        {
          word,
          lines: change.after,
          before: change.before,
        },
      );
    }
    const what = change.at === "next" ? t("printPage.tool.next") : columnName(change.at);
    const before = change.before === undefined ? "" : wordName(change.before);
    if (change.after === undefined) return t("printReview.startRemoved", { what, before });
    const word = wordName(change.after);
    return t(
      change.before === undefined
        ? "printReview.startNew"
        : change.estimated
          ? "printReview.startEstimated"
          : "printReview.startWas",
      { what, word, before },
    );
  };
  const changes = changesOf(item.current, item.content, perPage, item.proposed);

  const problem =
    item.problem &&
    pageFailure(
      t,
      undefined,
      item.problem,
      {
        page: item.page,
        firstPage: layout.firstPage,
        lastPage: layout.lastPage,
        columns: perPage,
        lines: layout.linesPerColumn,
        breaks: (item.content.breaks ?? []).map(wordKeyOf),
        wordName,
        columnName,
      },
      "printReview.problem",
    ).message;

  if (isError) {
    return (
      <div role="alert" className="flex flex-wrap items-center gap-3">
        <p>{t("bible.chapter.error")}</p>
        <Button size="sm" onClick={retry}>
          {t("bible.retry")}
        </Button>
      </div>
    );
  }
  if (!text) return <p className="text-fg-muted">{t("printPage.loading")}</p>;
  return (
    <>
      <FormError message={problem ?? ""} />
      <div className="flex flex-col gap-1">
        <h4 className="font-semibold">{t("printReview.changes")}</h4>
        {changes.length === 0 ? (
          <p>{t("printReview.noChanges")}</p>
        ) : (
          <ul className="list-disc pl-5">
            {changes.map((change) => {
              const line = describe(change);
              return <li key={line}>{line}</li>;
            })}
          </ul>
        )}
      </div>
      {font.status === "error" && (
        <FailedFont retry={font.retry}>{t("bible.book.fontError")}</FailedFont>
      )}
      {font.status === "ready" && (
        <div className="grid gap-4 lg:grid-cols-2">
          <Side
            title={t("printReview.current")}
            data={item.current}
            {...{ text, books, layout, geometry, chapterName }}
          />
          {item.proposed && (
            <Side
              title={t("printReview.proposed")}
              data={item.proposed}
              {...{ text, books, layout, geometry, chapterName }}
            />
          )}
        </div>
      )}
    </>
  );
}

function FailedFont({ retry, children }: { retry: () => void; children: ReactNode }) {
  const { t } = useTranslation();
  return (
    <div role="alert" className="flex flex-wrap items-center gap-3">
      <p>{children}</p>
      <Button size="sm" onClick={retry}>
        {t("bible.retry")}
      </Button>
    </div>
  );
}

function Side({
  title,
  data,
  text,
  books,
  layout,
  geometry,
  chapterName,
}: {
  title: string;
  data: PrintPageData;
  text: NonNullable<ReturnType<typeof useEditorWords>["text"]>;
  books: readonly BibleStructureBook[];
  layout: PrintLayout;
  geometry: ReturnType<typeof geometryOf>;
  chapterName: (book: number, chapter: number) => string;
}) {
  const preview = useMemo(
    () => buildPreview(text, books, layout, geometry, data.page, stateOfData(data, layout)),
    [text, books, layout, geometry, data],
  );
  return (
    <PagePreview
      title={title}
      page={preview.page}
      geometry={geometry}
      range={rangeOf(text, preview.from, preview.to, chapterName)}
      lines={data.lineCount ?? layout.linesPerColumn}
      estimated={preview.estimated}
    />
  );
}
