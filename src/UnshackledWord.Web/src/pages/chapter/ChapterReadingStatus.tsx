import { useCallback, useEffect, useRef, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { useToast } from "@/components/Toast";
import { describeApiError } from "@/lib/api";
import type { ReadingChange } from "@/lib/reading/chapterStore";
import type { ChapterReadingHandle } from "@/lib/reading/useChapterReading";

export interface ChapterReadingStatusProps {
  reading: ChapterReadingHandle;
  /** verse numbers the reader shows */
  verses: readonly number[];
}

/** Progress of the open chapter under its title, plus the toasts (undo after a change, failed save). */
export function ChapterReadingStatus({ reading, verses }: ChapterReadingStatusProps) {
  const { t } = useTranslation();
  const toast = useToast();
  const { store, onSaveError } = reading;
  const count = useSyncExternalStore(
    store.subscribe,
    useCallback(() => verses.filter((v) => store.isRead(v)).length, [store, verses]),
  );
  const change = useSyncExternalStore(store.subscribe, store.lastChange);

  useEffect(() => {
    onSaveError.current = (error) =>
      toast.show(describeApiError(error, t("reading.saveError")), "error", { key: "reading" });
    return () => {
      onSaveError.current = undefined;
    };
  }, [onSaveError, toast, t]);

  // a change from before this mount (tracking switched off and on) is not announced again
  const announced = useRef<ReadingChange | undefined>(change);
  useEffect(() => {
    if (!change || announced.current === change) return;
    announced.current = change;
    const { verses: changed, read } = change;
    const first = changed[0] ?? 0;
    const last = changed[changed.length - 1] ?? 0;
    const state = read ? "read" : "unread";
    const message =
      changed.length === 1
        ? t(`reading.toast.${state}One`, { verse: first })
        : last - first + 1 === changed.length
          ? t(`reading.toast.${state}Range`, { first, last })
          : t(`reading.toast.${state}Many`, { number: changed.length });
    toast.show(message, "success", {
      key: "reading",
      action: { label: t("reading.undo"), onAction: () => store.undo(change) },
    });
  }, [change, store, toast, t]);

  return (
    <div className="mt-4">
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
  );
}
