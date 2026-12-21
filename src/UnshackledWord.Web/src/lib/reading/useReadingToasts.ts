import { useEffect, useRef, useSyncExternalStore } from "react";
import { useTranslation } from "react-i18next";
import { useToast } from "@/components/Toast";
import { describeApiError } from "@/lib/api";
import type { ReadingChange } from "./chapterStore";
import type { ChapterReadingHandle } from "./useChapterReading";

/** Toasts of an open chapter: undo after every change of the reader, and a failed save. */
export function useReadingToasts({ store, onSaveError }: ChapterReadingHandle): void {
  const { t } = useTranslation();
  const toast = useToast();
  const change = useSyncExternalStore(store.subscribe, store.lastChange);

  // stays set after unmounting: a save may still fail when the reader has moved on to another chapter or page
  useEffect(() => {
    onSaveError.current = (error) =>
      toast.show(describeApiError(error, t("reading.saveError")), "error", { key: "reading" });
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
}
