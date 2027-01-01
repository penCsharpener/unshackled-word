import { useQuery } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Link, Navigate, useParams } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { readingKeys, readingsApi } from "@/lib/readings/api";
import type { StudyGoal } from "@/lib/readings/goalTypes";
import { GoalForm } from "./books/goals/GoalForm";
import { GoalNotice } from "./books/goals/GoalNotice";
import { useStudyGoal } from "./books/goals/useStudyGoals";
import { bookId as routeId } from "./books/useLibraryBook";

/** `/books/goals/new` */
export function NewStudyGoalPage() {
  const { status } = useAuth();
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  return <WithReadings />;
}

/** `/books/goals/:id/edit`; a closed goal is reopened first. */
export function EditStudyGoalPage() {
  const { t } = useTranslation();
  const { status } = useAuth();
  const id = routeId(useParams().id);
  const goal = useStudyGoal(id);
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  // the form starts from these values, so not from what was cached
  if (!goal.data || !goal.isFetchedAfterMount) {
    return <GoalNotice missing={goal.data === null} error={goal.error} />;
  }
  if (goal.data.state !== "open") {
    return (
      <GoalNotice>
        <p>{t("studyGoals.closedEdit")}</p>
        <Link to={`/books/goals/${id}`} className="self-start text-accent underline">
          {goal.data.name}
        </Link>
      </GoalNotice>
    );
  }
  return <WithReadings key={id} goal={goal.data} />;
}

/** The form needs the own readings: they tell how a picked book enters the goal. */
function WithReadings({ goal }: { goal?: StudyGoal }) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const readings = useQuery({
    queryKey: readingKeys.list(user?.userId),
    queryFn: ({ signal }) => readingsApi.list(signal),
    enabled: !!user,
    staleTime: 0,
  });
  if (!readings.data) {
    return (
      <GoalNotice>
        {readings.isError ? (
          <div className="flex flex-col items-start gap-2">
            <FormError message={describeApiError(readings.error, t("bookReading.listFailed"))} />
            <Button className="pointer-coarse:min-h-11" onClick={() => void readings.refetch()}>
              {t("library.retry")}
            </Button>
          </div>
        ) : (
          <p className="text-fg-muted">{t("bookReading.loading")}</p>
        )}
      </GoalNotice>
    );
  }
  return <GoalForm goal={goal} readings={readings.data} />;
}
