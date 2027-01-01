import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { formatDay } from "@/lib/readings/format";
import { useStudyGoals } from "../goals/useStudyGoals";

/** "Studienziele" of the book page: the own goals that contain this reading. */
export function BookGoals({ readingId }: { readingId: number }) {
  const { t, i18n } = useTranslation();
  const goals = useStudyGoals().data?.filter((goal) =>
    goal.readings.some((reading) => reading.readingId === readingId),
  );
  if (!goals?.length) return null;
  return (
    <section className="flex flex-col gap-3 rounded-lg border border-border bg-surface p-4">
      <h2 className="text-lg font-semibold">{t("studyGoals.title")}</h2>
      <ul className="flex flex-col gap-1">
        {goals.map((goal) => (
          <li key={goal.id}>
            <Link
              to={`/books/goals/${goal.id}`}
              className="text-accent underline pointer-coarse:inline-block pointer-coarse:py-2.5"
            >
              {goal.name}
            </Link>{" "}
            <span className="text-sm text-fg-muted">
              {goal.state === "open"
                ? t("studyGoals.until", { date: formatDay(goal.dueDate, i18n.language) })
                : t(`studyGoals.state.${goal.state}`)}
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}
