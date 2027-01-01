import type { TFunction } from "i18next";
import { calendarDate } from "@/lib/dashboard/activity";
import type { ReadingEntry, ReadingNumbers } from "./types";

/** Share of the pages read, rounded down, so 100 % means all of them. */
export const percent = ({ pagesRead, pagesTotal }: ReadingNumbers): number =>
  pagesTotal > 0 ? Math.floor((pagesRead / pagesTotal) * 100) : 0;

/** "heute 10 von 25 Seiten" or "Seit 3 Tagen fällig" of a card; "" without a due date or with nothing left. */
export function dueText(t: TFunction, { due, pagesRemaining }: ReadingNumbers): string {
  if (!due || pagesRemaining === 0) return "";
  if (due.overdueDays > 0) return t("bookNumbers.overdue", { count: due.overdueDays });
  return due.pagesPerDay === undefined
    ? ""
    : t("bookNumbers.today", { today: due.today, count: due.pagesPerDay });
}

const dayNumber = (value: string) => Date.parse(`${value}T00:00:00Z`) / 86_400_000;

/** Days from `from` to `to`, both `yyyy-MM-dd`. */
export const daysBetween = (from: string, to: string): number => dayNumber(to) - dayNumber(from);

/** ", 3 Tage vor dem Termin" behind a forecast; "" without a due date or once it has passed. */
export function dueGapText(t: TFunction, finishOn: string, due: ReadingNumbers["due"]): string {
  if (!due || due.overdueDays > 0) return "";
  const gap = daysBetween(finishOn, due.on);
  if (gap === 0) return `, ${t("bookNumbers.onDue")}`;
  return `, ${t(gap > 0 ? "bookNumbers.beforeDue" : "bookNumbers.afterDue", { count: Math.abs(gap) })}`;
}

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
