import { useQueries } from "@tanstack/react-query";
import { memo } from "react";
import { useTranslation } from "react-i18next";
import { useAuth } from "@/lib/auth/AuthContext";
import { readingKeys, readingsApi } from "@/lib/readings/api";
import { daysBetween, formatDay } from "@/lib/readings/format";
import type { GoalPick } from "@/lib/readings/goalPicks";
import { localToday } from "@/lib/readings/rules";

/** What the picked books add up to, and the pages per day until the due date. */
export const GoalSum = memo(function GoalSum({
  picked,
  dueDate,
}: {
  picked: GoalPick[];
  dueDate: string;
}) {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const today = localToday();
  // the pages recorded today still belong to today's number
  const readings = useQueries({
    queries: picked
      .flatMap((book) => book.openReadings)
      .map((id) => ({
        queryKey: readingKeys.one(id, user?.userId),
        queryFn: ({ signal }: { signal: AbortSignal }) => readingsApi.one(id, signal),
      })),
  });
  const counted = picked.filter((book) => book.pagesTotal > 0);
  if (counted.length === 0) return null;
  const total = counted.reduce((sum, book) => sum + book.pagesTotal, 0);
  const read = counted.reduce((sum, book) => sum + book.pagesRead, 0);
  const newToday = readings
    .flatMap((query) => query.data?.entries ?? [])
    .reduce((sum, entry) => sum + (entry.readOn === today ? entry.newPages : 0), 0);
  const left = total - read;
  const days = dueDate >= today ? daysBetween(today, dueDate) + 1 : 0;
  return (
    <div className="flex flex-col gap-1 rounded-md bg-surface-muted p-3" aria-live="polite">
      <p>
        {t("studyGoals.sumBooks", { count: counted.length })}{" "}
        {t("studyGoals.sumPages", { count: total, read })}
      </p>
      {days > 0 && left > 0 && (
        <p className="font-semibold">
          {t("studyGoals.sumPerDay", {
            date: formatDay(dueDate, i18n.language),
            count: Math.ceil((left + newToday) / days),
          })}
        </p>
      )}
    </div>
  );
});
