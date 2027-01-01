import { useMutation, useQueryClient } from "@tanstack/react-query";
import { memo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, Navigate, useNavigate, useParams } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { ReadingProgressBar } from "@/components/ReadingProgressBar";
import { StatusBadge } from "@/components/StatusBadge";
import { useToast } from "@/components/Toast";
import { ApiError, describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { authorName } from "@/lib/library/form";
import { goalKeys, readingProblem, refreshReadings } from "@/lib/readings/api";
import { formatDay } from "@/lib/readings/format";
import { storeGoal, studyGoalsApi } from "@/lib/readings/goals";
import { type GoalReading, goalBookIds, type StudyGoal } from "@/lib/readings/goalTypes";
import type { ReadingState } from "@/lib/readings/types";
import { GoalNotice } from "./books/goals/GoalNotice";
import { useStudyGoal } from "./books/goals/useStudyGoals";
import { NumbersBlock } from "./books/NumbersBlock";
import { ProgressCard } from "./books/reading/ProgressCard";
import { bookId as routeId } from "./books/useLibraryBook";

const CARD = "flex flex-col gap-3 rounded-lg border border-border bg-surface p-4";
const STATE_TONE = { open: "info", finished: "ok", abandoned: "neutral" } as const;

/** `/books/goals/:id`: the numbers over all books of a goal, its books and its state (roadmap 0047.7f). */
export function StudyGoalPage() {
  const { status } = useAuth();
  const id = routeId(useParams().id);
  const goal = useStudyGoal(id);
  if (status === "loading") return null;
  if (status === "anonymous") return <Navigate to="/login" replace />;
  if (!goal.data) return <GoalNotice missing={goal.data === null} error={goal.error} />;
  return <GoalView key={goal.data.id} goal={goal.data} />;
}

function useGoalState(goal: StudyGoal) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();
  const sending = useRef(false);
  const { mutate, isPending } = useMutation({
    mutationFn: (state: ReadingState) =>
      studyGoalsApi.update(goal.id, {
        name: goal.name,
        dueDate: goal.dueDate,
        bookIds: goalBookIds(goal),
        state,
      }),
    onSuccess: (saved, state) => {
      storeGoal(queryClient, saved, user?.userId);
      toast.show(t(`studyGoals.changed.${state}`));
    },
    onError: (error) => {
      const code = readingProblem(error);
      toast.show(
        code === "goalClosed" || code === "notFound"
          ? t(`studyGoals.errors.${code}`)
          : describeApiError(error, t("studyGoals.saveFailed")),
        "error",
      );
      // the page was behind
      refreshReadings(queryClient);
    },
    onSettled: () => {
      sending.current = false;
    },
  });
  return {
    busy: isPending,
    set: (state: ReadingState) => {
      if (sending.current) return;
      sending.current = true;
      mutate(state);
    },
  };
}

function GoalView({ goal }: { goal: StudyGoal }) {
  const { t, i18n } = useTranslation();
  const state = useGoalState(goal);
  const { numbers } = goal;
  const open = goal.state === "open";
  const full = open && numbers.pagesTotal > 0 && numbers.pagesRemaining === 0;
  const finish = (
    <Button
      className="pointer-coarse:min-h-11"
      variant={full ? "primary" : "secondary"}
      disabled={state.busy}
      onClick={() => state.set("finished")}
    >
      {t("studyGoals.finish")}
    </Button>
  );
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <Link
        to="/books?tab=goals"
        className="self-start text-accent underline pointer-coarse:-my-2.5 pointer-coarse:py-2.5"
      >
        ← {t("studyGoals.title")}
      </Link>
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h1 className="text-2xl font-semibold break-words">{goal.name}</h1>
          <p className="text-fg-muted">
            {t("studyGoals.goalUntil", { date: formatDay(goal.dueDate, i18n.language) })} ·{" "}
            {t("studyGoals.books", { count: goalBookIds(goal).length })}
          </p>
        </div>
        {open ? (
          <Link
            to={`/books/goals/${goal.id}/edit`}
            className={`${buttonClasses()} pointer-coarse:min-h-11`}
          >
            {t("studyGoals.edit")}
          </Link>
        ) : (
          <StatusBadge tone={STATE_TONE[goal.state]}>
            {t(`studyGoals.state.${goal.state}`)}
          </StatusBadge>
        )}
      </div>
      {numbers.pagesTotal === 0 ? (
        <div className={CARD}>
          <p>{t("studyGoals.noPages")}</p>
        </div>
      ) : (
        <ProgressCard numbers={numbers}>
          {full && (
            <div className="flex flex-wrap items-center justify-between gap-2 rounded-md bg-surface-muted p-3">
              <p>{t("studyGoals.allRead")}</p>
              {finish}
            </div>
          )}
          {open && <NumbersBlock numbers={numbers} dueDate={goal.dueDate} />}
        </ProgressCard>
      )}
      <Books readings={goal.readings} />
      <section className={CARD}>
        <h2 className="text-lg font-semibold">{t("studyGoals.end")}</h2>
        <p className="text-sm text-fg-muted">{t("studyGoals.endHelp")}</p>
        <div className="flex flex-wrap gap-2">
          {open ? (
            <>
              {!full && finish}
              <Button
                className="pointer-coarse:min-h-11"
                variant="ghost"
                disabled={state.busy}
                onClick={() => state.set("abandoned")}
              >
                {t("studyGoals.giveUp")}
              </Button>
            </>
          ) : (
            <Button
              className="pointer-coarse:min-h-11"
              disabled={state.busy}
              onClick={() => state.set("open")}
            >
              {t("studyGoals.reopen")}
            </Button>
          )}
          <DeleteGoal goal={goal} />
        </div>
      </section>
    </section>
  );
}

const Books = memo(function Books({ readings }: { readings: GoalReading[] }) {
  const { t } = useTranslation();
  return (
    <section className="flex flex-col gap-3">
      <h2 className="text-lg font-semibold">{t("studyGoals.booksTitle")}</h2>
      <p className="text-sm text-fg-muted">{t("studyGoals.booksHelp")}</p>
      <ul className="flex flex-col gap-3">
        {readings.map((reading) => (
          <BookRow key={reading.readingId} reading={reading} />
        ))}
      </ul>
    </section>
  );
});

const BookRow = memo(function BookRow({ reading }: { reading: GoalReading }) {
  const { t, i18n } = useTranslation();
  const { book, state, pagesRead, pagesTotal, dueDate, dueAfterGoal } = reading;
  return (
    <li className="flex min-w-0 flex-col rounded-lg border border-border bg-surface p-3">
      <Link
        to={`/books/${book.id}`}
        className="flex flex-col gap-2 rounded-md hover:bg-surface-muted"
      >
        <span className="flex flex-wrap items-start justify-between gap-2">
          <span className="flex min-w-0 flex-col">
            <span className="font-semibold break-words">{book.title}</span>
            <span className="text-sm text-fg-muted">{book.authors.map(authorName).join("; ")}</span>
          </span>
          {state !== "open" && (
            <StatusBadge tone={STATE_TONE[state]}>{t(`bookReading.state.${state}`)}</StatusBadge>
          )}
        </span>
        <ReadingProgressBar
          read={pagesRead}
          total={pagesTotal}
          label={t("bookReading.ofPages", { read: pagesRead, count: pagesTotal })}
        />
        {state === "abandoned" ? (
          <span className="text-sm text-fg-muted">{t("studyGoals.notCounted")}</span>
        ) : (
          state === "open" &&
          dueDate && (
            <span className="text-sm text-fg-muted">
              {t("studyGoals.ownDue", { date: formatDay(dueDate, i18n.language) })}
            </span>
          )
        )}
        {dueAfterGoal && <span className="text-sm">{t("studyGoals.dueAfterGoal")}</span>}
      </Link>
    </li>
  );
});

/** "Löschen" with its question, the only one of a goal. */
function DeleteGoal({ goal }: { goal: StudyGoal }) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [asking, setAsking] = useState(false);
  const remove = useMutation({
    mutationFn: async () => {
      try {
        await studyGoalsApi.remove(goal.id);
      } catch (error) {
        // gone already, which is what was asked for
        if (!(error instanceof ApiError && error.status === 404)) throw error;
      }
    },
    onSuccess: async () => {
      toast.show(t("studyGoals.deleted", { name: goal.name }));
      await navigate("/books?tab=goals");
      queryClient.removeQueries({ queryKey: goalKeys.one(goal.id, user?.userId) });
      void queryClient.invalidateQueries({ queryKey: goalKeys.lists });
    },
  });
  const close = () => {
    remove.reset();
    setAsking(false);
  };
  return (
    <>
      <Button className="pointer-coarse:min-h-11" variant="ghost" onClick={() => setAsking(true)}>
        {t("studyGoals.delete")}
      </Button>
      <Dialog
        touch
        open={asking}
        onClose={close}
        dismissible={!remove.isPending}
        title={t("studyGoals.deleteTitle")}
        footer={
          <>
            <Button className="pointer-coarse:min-h-11" disabled={remove.isPending} onClick={close}>
              {t("bookReading.cancel")}
            </Button>
            <Button
              className="pointer-coarse:min-h-11"
              variant="primary"
              disabled={remove.isPending}
              onClick={() => remove.mutate()}
            >
              {t("studyGoals.deleteConfirm")}
            </Button>
          </>
        }
      >
        <div className="flex flex-col gap-3">
          <p>{t("studyGoals.deleteQuestion", { name: goal.name })}</p>
          <FormError
            message={remove.error ? describeApiError(remove.error, t("studyGoals.saveFailed")) : ""}
          />
        </div>
      </Dialog>
    </>
  );
}
