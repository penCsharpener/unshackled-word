import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link, useSearchParams } from "react-router";
import { Button } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { Pagination, pageCountOf } from "@/components/Pagination";
import { Select } from "@/components/Select";
import { bibleApi } from "@/lib/bible/api";
import { bookName } from "@/lib/bible/books";
import { useBibleStructure } from "@/lib/bible/queries";
import { speakerKeys } from "@/lib/bible/speakers";
import type { OpenSpeakerPassage, SpeakerImportBook } from "@/lib/bible/types";
import { formatStamp } from "@/lib/format";
import { passageHref, passageLabel, speakerName } from "./shared";

const COUNTS = [
  "sourceWords",
  "aligned",
  "withSpeaker",
  "filled",
  "open",
  "spansKept",
  "spansCorrected",
  "spansOpened",
] as const satisfies readonly (keyof SpeakerImportBook)[];

/** Passages (in Bible order) under their book. */
function byBook(passages: readonly OpenSpeakerPassage[]) {
  const groups: { bookId: number; items: OpenSpeakerPassage[] }[] = [];
  for (const passage of passages) {
    const last = groups.at(-1);
    if (last?.bookId === passage.bibleBookId) last.items.push(passage);
    else groups.push({ bookId: passage.bibleBookId, items: [passage] });
  }
  return groups;
}

/** "Offen": passages without a speaker, tags whose word no longer matches, and the counts of the import report. */
export function SpeakerOpenTab() {
  const { t, i18n } = useTranslation();
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number(params.get("page")) || 1);
  const bookId = Number(params.get("book")) || undefined;
  const books = useBibleStructure().data;
  const open = useQuery({
    queryKey: [...speakerKeys.open, bookId ?? 0, page],
    queryFn: ({ signal }) => bibleApi.openSpeakers(bookId, page, signal),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
  const data = open.data;
  const nameOfBook = (id: number) => {
    const book = books?.find((b) => b.id === id);
    return book ? bookName(book, i18n.language) : String(id);
  };
  const names = (ids: readonly number[]) =>
    ids.map((id) => speakerName(data?.speakers ?? [], id, i18n.language)).join(", ");
  const report = data?.report.filter((r) => !bookId || r.bibleBookId === bookId) ?? [];
  const number = new Intl.NumberFormat(i18n.language);

  return (
    <div className="flex flex-col gap-4">
      <Select
        label={t("speakerReview.book")}
        value={String(bookId ?? "")}
        options={[
          { value: "", label: t("speakerReview.allBooks") },
          ...(books ?? []).map((b) => ({
            value: String(b.id),
            label: bookName(b, i18n.language),
          })),
        ]}
        onChange={(value) =>
          setParams((current) => {
            if (value) current.set("book", value);
            else current.delete("book");
            current.delete("page");
            return current;
          })
        }
      />
      {open.isError && (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <p>{t("speakerReview.openError")}</p>
          <Button variant="secondary" size="sm" onClick={() => void open.refetch()}>
            {t("bible.retry")}
          </Button>
        </div>
      )}
      {!data && !open.isError && (
        <p role="status" className="text-sm text-fg-muted">
          {t("speakerReview.loading")}
        </p>
      )}
      {data && (
        <>
          <section className="flex flex-col gap-2" aria-labelledby="speaker-open-passages">
            <h2 id="speaker-open-passages" className="text-lg font-semibold">
              {t("speakerReview.passages", { count: data.total })}
            </h2>
            {data.total === 0 && <EmptyState>{t("speakerReview.noPassages")}</EmptyState>}
            {byBook(data.passages).map((group) => (
              <div key={group.bookId} className="flex flex-col gap-1">
                <h3 className="font-medium">{nameOfBook(group.bookId)}</h3>
                <ul className="grid gap-1">
                  {group.items.map((p) => (
                    <li
                      key={`${p.chapter}:${p.fromVerse}`}
                      className="flex flex-wrap items-baseline gap-x-3 gap-y-1 rounded-md bg-surface-muted px-3 py-2 text-sm"
                    >
                      <Link
                        to={passageHref(p.bibleBookId, p.chapter, p.fromVerse, true)}
                        className="font-medium text-accent underline"
                      >
                        {passageLabel(
                          books,
                          i18n.language,
                          p.bibleBookId,
                          p.chapter,
                          p.fromVerse,
                          p.toVerse,
                        )}
                      </Link>
                      <span className="text-fg-muted">
                        {t("speakerReview.words", { count: p.words })}
                      </span>
                      <span className="break-words">
                        {p.candidates.length > 0
                          ? t("speakerReview.candidates", { names: names(p.candidates) })
                          : t("speakerReview.noCandidates")}
                      </span>
                    </li>
                  ))}
                </ul>
              </div>
            ))}
            <Pagination
              page={page}
              pageCount={pageCountOf(data.total, data.pageSize)}
              onPageChange={(next) =>
                setParams((current) => {
                  current.set("page", String(next));
                  return current;
                })
              }
            />
          </section>
          <section className="flex flex-col gap-2" aria-labelledby="speaker-open-tags">
            <h2 id="speaker-open-tags" className="text-lg font-semibold">
              {t("speakerReview.staleTags", { count: data.staleTagCount })}
            </h2>
            <ul className="grid gap-1">
              {data.staleTags.map((tag) => (
                <li
                  key={`${tag.bibleBookId}:${tag.chapter}:${tag.verse}:${tag.position}:${tag.occurrence}`}
                  className="flex flex-wrap items-baseline gap-x-3 gap-y-1 rounded-md bg-surface-muted px-3 py-2 text-sm"
                >
                  <Link
                    to={passageHref(tag.bibleBookId, tag.chapter, tag.verse, true)}
                    className="font-medium text-accent underline"
                  >
                    {passageLabel(
                      books,
                      i18n.language,
                      tag.bibleBookId,
                      tag.chapter,
                      tag.verse,
                      tag.verse,
                    )}
                  </Link>
                  <span>{t(`speakerReview.problem.${tag.problem}`)}</span>
                  <span className="text-fg-muted">
                    {tag.speakerId === undefined
                      ? t("bible.speakers.edit.narrator")
                      : names([tag.speakerId])}{" "}
                    · {formatStamp(tag.updatedAt, i18n.language)}
                  </span>
                </li>
              ))}
            </ul>
          </section>
          <section className="flex flex-col gap-2" aria-labelledby="speaker-open-report">
            <h2 id="speaker-open-report" className="text-lg font-semibold">
              {t("speakerReview.report")}
            </h2>
            {report.length === 0 ? (
              <EmptyState>
                {t(
                  data.report.length === 0
                    ? "speakerReview.noReport"
                    : "speakerReview.noReportBook",
                )}
              </EmptyState>
            ) : (
              <dl className="grid grid-cols-2 gap-x-4 gap-y-1 text-sm sm:grid-cols-4">
                {COUNTS.map((key) => (
                  <div key={key}>
                    <dt className="text-fg-muted">{t(`speakerReview.counts.${key}`)}</dt>
                    <dd className="font-medium tabular-nums">
                      {number.format(report.reduce((sum, r) => sum + r[key], 0))}
                    </dd>
                  </div>
                ))}
              </dl>
            )}
          </section>
        </>
      )}
    </div>
  );
}
