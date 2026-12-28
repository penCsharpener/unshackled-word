import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { Pagination } from "@/components/Pagination";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { bookName, chapterPath } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import { colorLayerApi, colorLayerKeys } from "@/lib/colorLayers/api";
import type { ColorLayer } from "@/lib/colorLayers/types";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import { ColorSpanRow } from "./ColorSpanRow";

/** The tab "Markierungen" of a layer: the reader tags by book, and what no longer matches the text (roadmap 0044.6f). */
export function ColorSpanList({ layer }: { layer: ColorLayer }) {
  const { t, i18n } = useTranslation();
  const userId = useAuth().user?.userId ?? null;
  const reader = useReaderLevel();
  const books = useBibleStructure().data;
  const [page, setPage] = useState(1);
  const query = useQuery({
    queryKey: colorLayerKeys.spanPage(layer.id, userId, page, reader.level),
    queryFn: ({ signal }) => colorLayerApi.spans(layer.id, page, reader.level, signal),
    enabled: reader.ready,
    placeholderData: keepPreviousData,
    refetchOnMount: "always",
  });
  const data = query.data;
  const pageCount = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  // the last tag of the last page was removed
  if (data && !query.isPlaceholderData && page > pageCount) setPage(pageCount);

  if (query.isError) {
    return <FormError message={describeApiError(query.error, t("colorLayers.tags.loadFailed"))} />;
  }
  if (!data || !books) {
    return <p className="text-sm text-fg-muted">{t("colorLayers.loading")}</p>;
  }
  const nameOf = (bookId: number) => {
    const book = books.find((other) => other.id === bookId);
    return book ? bookName(book, i18n.language) : String(bookId);
  };
  // the items come ordered by book
  const groups = new Map<number, typeof data.items>();
  for (const item of data.items) {
    const group = groups.get(item.bibleBookId);
    if (group) group.push(item);
    else groups.set(item.bibleBookId, [item]);
  }

  return (
    <div className="flex flex-col gap-4">
      <p className="text-sm text-fg-muted">{t("colorLayers.spans", { count: data.total })}</p>
      {data.stale.length > 0 && (
        <div className="flex flex-col gap-1 rounded-lg border border-border bg-surface p-4">
          <p className="text-sm">
            {t("colorLayers.tags.staleSpans", { count: data.staleSpans })},{" "}
            {t("colorLayers.tags.staleExceptions", { count: data.staleExceptions })}
          </p>
          <ul className="flex flex-wrap gap-x-4 gap-y-1 text-sm">
            {data.stale.map((entry, index) => (
              // several exceptions of a rule can stand in one verse
              // biome-ignore lint/suspicious/noArrayIndexKey: plain links without state
              <li key={index}>
                <Link
                  to={`${chapterPath({ bookId: entry.bibleBookId, chapter: entry.chapter })}${entry.verse ? `#v${entry.verse}` : ""}`}
                  className="text-accent hover:underline"
                >
                  {entry.verse
                    ? t("colorLayers.tags.reference", {
                        book: nameOf(entry.bibleBookId),
                        chapter: entry.chapter,
                        verses: entry.verse,
                      })
                    : `${nameOf(entry.bibleBookId)} ${entry.chapter}`}
                </Link>
              </li>
            ))}
          </ul>
        </div>
      )}
      {data.total === 0 && <EmptyState>{t("colorLayers.tags.empty")}</EmptyState>}
      {[...groups].map(([bookId, items]) => (
        <section key={bookId} className="flex flex-col gap-2">
          <h2 className="font-semibold">{nameOf(bookId)}</h2>
          <ul className="flex flex-col gap-2">
            {items.map((item) => (
              <ColorSpanRow
                key={item.spanId}
                layerId={layer.id}
                item={item}
                styles={layer.styles}
                bookName={nameOf(item.bibleBookId)}
                level={reader.level}
                editable={layer.mine}
              />
            ))}
          </ul>
        </section>
      ))}
      {pageCount > 1 && <Pagination page={page} pageCount={pageCount} onPageChange={setPage} />}
    </div>
  );
}
