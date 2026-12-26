import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { useSearchParams } from "react-router";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { Pagination, pageCountOf } from "@/components/Pagination";
import { bibleApi } from "@/lib/bible/api";
import { useBibleStructure } from "@/lib/bible/queries";
import { speakerKeys } from "@/lib/bible/speakers";
import { useReaderLevel } from "@/lib/revision/readerLevel";
import { SpeakerProposalRow } from "./SpeakerProposalRow";

const PAGE_SIZE = 20;

/** "Vorschläge": suggestions of users, pending first. */
export function SpeakerProposalsTab() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number(params.get("page")) || 1);
  const books = useBibleStructure().data;
  const { level } = useReaderLevel();
  const [done, setDone] = useState<"accepted" | "rejected">();
  const onDone = useCallback((message: "accepted" | "rejected") => setDone(message), []);
  const list = useQuery({
    queryKey: [...speakerKeys.review, page],
    queryFn: ({ signal }) => bibleApi.speakerProposals(page, PAGE_SIZE, signal),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
  const data = list.data;

  return (
    <div className="flex flex-col gap-3">
      {list.isError && (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <p>{t("speakerReview.loadError")}</p>
          <Button variant="secondary" size="sm" onClick={() => void list.refetch()}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      {!data && !list.isError && (
        <p role="status" className="text-sm text-fg-muted">
          {t("speakerReview.loading")}
        </p>
      )}
      <p role="status" className="text-sm text-fg-muted empty:hidden">
        {done ? t(`speakerReview.done.${done}`) : ""}
      </p>
      {data &&
        (data.total === 0 ? (
          <EmptyState>{t("speakerReview.empty")}</EmptyState>
        ) : (
          <>
            <p className="text-sm text-fg-muted">
              {t("speakerReview.count", { count: data.pending })}
            </p>
            <ul className="grid gap-3">
              {data.proposals.map((item) => (
                <SpeakerProposalRow
                  key={item.id}
                  item={item}
                  speakers={data.speakers}
                  books={books}
                  level={level}
                  onDone={onDone}
                />
              ))}
            </ul>
            <Pagination
              page={page}
              pageCount={pageCountOf(data.total, PAGE_SIZE)}
              onPageChange={(next) =>
                setParams((current) => {
                  current.set("page", String(next));
                  return current;
                })
              }
            />
          </>
        ))}
    </div>
  );
}
