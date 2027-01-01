import type { TFunction } from "i18next";
import { calendarDate } from "@/lib/dashboard/activity";
import type { Reading, ReadingEntry } from "./types";

/** Share of the pages read, rounded down, so 100 % means all of them. */
export const percent = ({ numbers }: Reading): number =>
  numbers.pagesTotal > 0 ? Math.floor((numbers.pagesRead / numbers.pagesTotal) * 100) : 0;

export const rangeLabel = (t: TFunction, { fromPage, toPage }: ReadingEntry): string =>
  fromPage === toPage
    ? t("bookReading.onePage", { page: fromPage })
    : t("bookReading.pageRange", { from: fromPage, to: toPage });

/** "7. Januar 2027"; `options` replaces the parts shown. */
export const formatDay = (
  value: string,
  language: string,
  options: Intl.DateTimeFormatOptions = { day: "numeric", month: "long", year: "numeric" },
): string => calendarDate(value).toLocaleDateString(language, options);
