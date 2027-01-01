import { useQuery } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { buttonClasses } from "@/components/Button";
import { DashboardCard } from "@/components/DashboardCard";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { useAuth } from "@/lib/auth/AuthContext";
import { formatPercent } from "@/lib/format";
import { goalKeys } from "@/lib/readings/api";
import { dueGapText, dueText, formatDay, percent } from "@/lib/readings/format";
import { studyGoalsApi } from "@/lib/readings/goals";
import type { StudyGoal } from "@/lib/readings/goalTypes";
import { useCountSkippedDays } from "@/lib/readings/skippedDays";

/** The open goal due next that has pages left, else the first one; null without an open goal. */
const nextGoal = (goals: StudyGoal[]): StudyGoal | null =>
  goals.find((goal) => goal.numbers.pagesRemaining > 0) ?? goals[0] ?? null;

function outlook(t: TFunction, language: string, { numbers }: StudyGoal, skipped: boolean) {
  if (numbers.pagesRemaining === 0) return t("bookNumbers.allRead");
  const finishOn = (skipped ? numbers.perCalendarDay : numbers.perReadingDay)?.finishOn;
  if (finishOn) {
    const finished = t("bookNumbers.finishedBy", { date: formatDay(finishOn, language) });
    return t("dashboard.cards.studyGoal.atThisPace", {
      finished: `${finished}${dueGapText(t, finishOn, numbers.due)}`,
    });
  }
  return numbers.noForecast === "tooFarAhead"
    ? t("bookNumbers.tooFar")
    : t("bookNumbers.noForecast");
}

/** Card "Studienziel" (roadmap 0047.8f): the goal due next; nothing without an open one. */
export const StudyGoalCard = memo(function StudyGoalCard() {
  const { t, i18n } = useTranslation();
  const { user } = useAuth();
  const skipped = useCountSkippedDays();
  const { data, status, errorUpdateCount, refetch } = useQuery({
    queryKey: goalKeys.open(user?.userId),
    queryFn: ({ signal }) => studyGoalsApi.list(signal, "open"),
    select: nextGoal,
    staleTime: 0,
  });
  // as on "Meine Bücher": no frame on the first load
  if (data === null || (status === "pending" && errorUpdateCount === 0)) return null;

  return (
    <DashboardCard
      heading={
        data
          ? t("dashboard.cards.studyGoal.headingDue", {
              date: formatDay(data.dueDate, i18n.language),
            })
          : t("dashboard.cards.studyGoal.heading")
      }
      status={status}
      onRetry={() => void refetch()}
      main={data?.name}
      action={
        data && (
          <Link to={`/books/goals/${data.id}`} className={buttonClasses()}>
            {t("dashboard.cards.studyGoal.open")}
          </Link>
        )
      }
    >
      {data && <GoalDetails goal={data} outlook={outlook(t, i18n.language, data, skipped)} />}
    </DashboardCard>
  );
});

function GoalDetails({ goal: { numbers }, outlook }: { goal: StudyGoal; outlook: string }) {
  const { t, i18n } = useTranslation();
  const { due, pagesRead, pagesTotal, pagesRemaining } = numbers;
  const today = dueText(t, numbers);
  return (
    <>
      <ReadingProgressBar
        read={pagesRead}
        total={pagesTotal}
        label={`${t("bookReading.ofPages", { read: pagesRead, count: pagesTotal })} (${formatPercent(percent(numbers), i18n.language)})`}
      />
      {due && today && (
        <p className="text-base text-fg">
          {due.overdueDays > 0
            ? `${today}. ${t("bookNumbers.overdueText", { date: formatDay(due.on, i18n.language), count: pagesRemaining })}`
            : `${t("bookNumbers.perDay", { count: due.pagesPerDay })}, ${today}`}
        </p>
      )}
      <p>{outlook}</p>
    </>
  );
}
