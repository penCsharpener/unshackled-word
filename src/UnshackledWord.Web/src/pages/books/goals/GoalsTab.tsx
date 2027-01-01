import { memo } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { EmptyState } from "@/components/EmptyState";
import { FormError } from "@/components/FormError";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { describeApiError } from "@/lib/api";
import { dueText, formatDay } from "@/lib/readings/format";
import { goalBookIds, type StudyGoal } from "@/lib/readings/goalTypes";
import type { ReadingState } from "@/lib/readings/types";
import { useStudyGoals } from "./useStudyGoals";

const GROUPS: ReadingState[] = ["open", "finished", "abandoned"];

/** The button of the page's head on this tab; with no goal the empty state has it. */
export function NewGoalLink() {
  const { t } = useTranslation();
  const goals = useStudyGoals();
  if (!goals.data?.length) return null;
  return (
    <Link
      to="/books/goals/new"
      className={`${buttonClasses({ variant: "primary" })} pointer-coarse:min-h-11`}
    >
      {t("studyGoals.new")}
    </Link>
  );
}

/** "Studienziele": the own goals by state, in the order of the server. */
export function GoalsTab() {
  const { t } = useTranslation();
  const list = useStudyGoals();

  if (!list.data) {
    return list.isError ? (
      <div className="flex flex-col items-start gap-2">
        <FormError message={describeApiError(list.error, t("studyGoals.listFailed"))} />
        <Button className="pointer-coarse:min-h-11" onClick={() => void list.refetch()}>
          {t("library.retry")}
        </Button>
      </div>
    ) : (
      <p className="text-fg-muted">{t("studyGoals.loading")}</p>
    );
  }
  const goals = list.data;
  if (goals.length === 0) {
    return (
      <EmptyState title={t("studyGoals.emptyTitle")}>
        <div className="flex flex-col items-start gap-3">
          <p>{t("studyGoals.empty")}</p>
          <Link
            to="/books/goals/new"
            className={`${buttonClasses({ variant: "primary" })} pointer-coarse:min-h-11`}
          >
            {t("studyGoals.new")}
          </Link>
        </div>
      </EmptyState>
    );
  }
  return (
    <div className="flex flex-col gap-6">
      {GROUPS.map((state) => {
        const group = goals.filter((goal) => goal.state === state);
        return (
          group.length > 0 && (
            <section key={state} className="flex flex-col gap-3">
              <h2 className="text-lg font-semibold">{t(`studyGoals.state.${state}`)}</h2>
              <ul className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                {group.map((goal) => (
                  <GoalItem key={goal.id} goal={goal} />
                ))}
              </ul>
            </section>
          )
        );
      })}
    </div>
  );
}

const GoalItem = memo(function GoalItem({ goal }: { goal: StudyGoal }) {
  const { t, i18n } = useTranslation();
  const { numbers } = goal;
  const due = dueText(t, numbers);
  return (
    <li className="flex min-w-0 flex-col rounded-lg border border-border bg-surface p-3">
      <Link
        to={`/books/goals/${goal.id}`}
        className="flex grow flex-col gap-2 rounded-md hover:bg-surface-muted"
      >
        <span className="flex min-w-0 flex-col">
          <span className="font-semibold break-words">{goal.name}</span>
          <span className="text-sm text-fg-muted">
            {t("studyGoals.books", { count: goalBookIds(goal).length })} ·{" "}
            {t("studyGoals.until", { date: formatDay(goal.dueDate, i18n.language) })}
          </span>
        </span>
        <ReadingProgressBar
          read={numbers.pagesRead}
          total={numbers.pagesTotal}
          label={t("bookReading.ofPages", {
            read: numbers.pagesRead,
            count: numbers.pagesTotal,
          })}
        />
        {due && <span className="text-sm text-fg-muted">{due}</span>}
      </Link>
    </li>
  );
});
