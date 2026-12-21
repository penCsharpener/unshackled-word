import { useCallback, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { Link, useParams } from "react-router";
import { buttonClasses } from "@/components/Button";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { Select } from "@/components/Select";
import { readingOverviewPath } from "@/lib/reading/paths";
import {
  READING_FAB_POSITIONS,
  type ReadingFabPosition,
  useReadingFabPosition,
} from "@/lib/reading/settings";
import type { ChapterReadingHandle } from "@/lib/reading/useChapterReading";
import { useReadingToasts } from "@/lib/reading/useReadingToasts";
import { ReadingFab } from "./ReadingFab";

export interface ChapterReadingStatusProps {
  reading: ChapterReadingHandle;
  /** verse numbers the reader shows */
  verses: readonly number[];
  /** next chapter and its name, for the floating button of a read chapter */
  nextPath?: string;
  nextLabel?: string;
}

/**
 * Progress of the open chapter under its title, the floating button with its setting, plus the toasts (undo after a
 * change, failed save).
 */
export function ChapterReadingStatus({
  reading,
  verses,
  nextPath,
  nextLabel,
}: ChapterReadingStatusProps) {
  const { t } = useTranslation();
  const { bookId, chapter } = useParams();
  const { store } = reading;
  const { position, setPosition } = useReadingFabPosition();
  const count = useSyncExternalStore(
    store.subscribe,
    useCallback(() => verses.filter((v) => store.isRead(v)).length, [store, verses]),
  );
  useReadingToasts(reading);

  return (
    <div className="mt-4 flex flex-wrap items-center gap-x-4 gap-y-2">
      <div className="min-w-60 flex-1">
        <ReadingProgressBar
          read={count}
          total={verses.length}
          label={
            count === verses.length
              ? t("reading.chapterDone")
              : t("reading.chapterProgress", { read: count, total: verses.length })
          }
        />
      </div>
      <Link
        to={readingOverviewPath({ bookId: Number(bookId), chapter: Number(chapter) })}
        className={buttonClasses({ variant: "ghost", size: "sm" })}
      >
        {t("reading.overview.link")}
      </Link>
      <Select
        label={t("reading.fab.setting")}
        value={position}
        onChange={(value) => setPosition(value as ReadingFabPosition)}
        options={READING_FAB_POSITIONS.map((value) => ({
          value,
          label: t(`reading.fab.${value}`),
        }))}
        className="font-sans text-fg-muted"
      />
      {position !== "off" && (
        <ReadingFab
          store={store}
          verses={verses}
          read={count}
          position={position}
          nextPath={nextPath}
          nextLabel={nextLabel}
        />
      )}
    </div>
  );
}
