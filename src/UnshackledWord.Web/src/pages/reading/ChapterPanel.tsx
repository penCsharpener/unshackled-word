import { useCallback, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { VerseGrid } from "@/components/VerseGrid";
import { chapterPath } from "@/lib/bible/books";
import type { ChapterRef } from "@/lib/bible/types";
import { type ChapterReadingHandle, useChapterReading } from "@/lib/reading/useChapterReading";
import { useReadingToasts } from "@/lib/reading/useReadingToasts";

export interface ChapterPanelProps {
  passId: number;
  chapter: ChapterRef;
  /** verse numbers of the chapter from the overview, never from the Bible structure; stable */
  verses: readonly number[];
  /** e.g. "Johannes 3" */
  reference: string;
  /** a finished read-through cannot be marked */
  disabled: boolean;
}

/** Verse grid of the chosen chapter with "Kapitel gelesen"; marks in the shown read-through (`passId`), not in the active one. */
export function ChapterPanel({ passId, chapter, verses, reference, disabled }: ChapterPanelProps) {
  const { t } = useTranslation();
  const { reading, failed, retry } = useChapterReading(chapter, true, verses, passId);
  return (
    <section id="reading-panel" aria-label={reference} className="flex scroll-mt-20 flex-col gap-3">
      {reading ? (
        <LoadedPanel
          reading={reading}
          verses={verses}
          reference={reference}
          chapter={chapter}
          disabled={disabled}
        />
      ) : failed ? (
        <div role="alert" className="flex flex-wrap items-center gap-3">
          <FormError message={t("reading.overview.error")} />
          <Button size="sm" onClick={retry}>
            {t("bible.retry")}
          </Button>
        </div>
      ) : (
        <p className="text-sm text-fg-muted">{t("reading.overview.loading")}</p>
      )}
    </section>
  );
}

function LoadedPanel({
  reading,
  verses,
  reference,
  chapter,
  disabled,
}: {
  reading: ChapterReadingHandle;
  verses: readonly number[];
  reference: string;
  chapter: ChapterRef;
  disabled: boolean;
}) {
  const { t } = useTranslation();
  const { store } = reading;
  useReadingToasts(reading);
  const count = useSyncExternalStore(
    store.subscribe,
    useCallback(() => verses.filter((v) => store.isRead(v)).length, [store, verses]),
  );
  const complete = count === verses.length;
  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="font-semibold">
          {t("reading.overview.chapterHeading", {
            reference,
            read: count,
            total: verses.length,
          })}
        </h3>
        <div className="flex flex-wrap gap-2">
          <Button size="sm" disabled={disabled} onClick={() => store.mark(verses, !complete)}>
            {t(complete ? "reading.overview.unmarkChapter" : "reading.overview.markChapter")}
          </Button>
          <Link
            to={chapterPath(chapter)}
            className={buttonClasses({ variant: "ghost", size: "sm" })}
          >
            {t("reading.overview.openInReader")}
          </Link>
        </div>
      </div>
      <p className="text-sm text-fg-muted">{t("reading.overview.gridHint")}</p>
      <VerseGrid
        store={store}
        verses={verses}
        label={t("reading.overview.grid", { reference })}
        disabled={disabled}
      />
    </>
  );
}
