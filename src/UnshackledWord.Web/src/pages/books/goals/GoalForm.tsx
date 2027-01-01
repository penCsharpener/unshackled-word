import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useCallback, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link, useNavigate } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { CreatablePicker, type PickerEntry } from "@/components/CreatablePicker";
import { FormError } from "@/components/FormError";
import { TextField } from "@/components/TextField";
import { useToast } from "@/components/Toast";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { libraryApi } from "@/lib/library/api";
import { readingProblem, refreshReadings } from "@/lib/readings/api";
import { type GoalPick, goalPicks, pickBook } from "@/lib/readings/goalPicks";
import { storeGoal, studyGoalsApi } from "@/lib/readings/goals";
import { MAX_GOAL_BOOKS, MAX_GOAL_NAME, type StudyGoal } from "@/lib/readings/goalTypes";
import { localToday } from "@/lib/readings/rules";
import type { Reading } from "@/lib/readings/types";
import { GoalSum } from "./GoalSum";

type Field = "name" | "dueDate" | "books";
type Errors = Partial<Record<Field | "form", string>>;

const FIELD_OF: Record<string, Field> = {
  name: "name",
  dueDate: "dueDate",
  books: "books",
  duplicateBook: "books",
  unknownBook: "books",
};

/** Name, due date and books of a study goal; `goal` absent: a new one. */
export function GoalForm({ goal, readings }: { goal?: StudyGoal; readings: Reading[] }) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const toast = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [name, setName] = useState(goal?.name ?? "");
  const [dueDate, setDueDate] = useState(goal?.dueDate ?? "");
  const [picked, setPicked] = useState<GoalPick[]>(() => (goal ? goalPicks(t, goal) : []));
  const [errors, setErrors] = useState<Errors>({});
  const sending = useRef(false);
  const today = localToday();

  // the picker is memoized: both stay the same
  const own = useRef(readings);
  own.current = readings;
  const search = useCallback(
    async (query: string, signal?: AbortSignal): Promise<GoalPick[]> =>
      (await libraryApi.books(query, signal)).books.map((book) => pickBook(t, book, own.current)),
    [t],
  );
  const change = useCallback((next: PickerEntry[]) => {
    // the picker hands back the entries of `search` and of the start value
    setPicked(next as GoalPick[]);
    setErrors((all) => ({ ...all, books: undefined }));
  }, []);

  const save = useMutation({
    mutationFn: () => {
      const input = { name: name.trim(), dueDate, bookIds: picked.map((book) => book.id) };
      return goal
        ? studyGoalsApi.update(goal.id, { ...input, state: goal.state })
        : studyGoalsApi.create(input);
    },
    onSuccess: async (saved) => {
      storeGoal(queryClient, saved, user?.userId);
      toast.show(t(goal ? "studyGoals.saved" : "studyGoals.created"));
      await navigate(`/books/goals/${saved.id}`);
    },
    onError: (error) => {
      sending.current = false;
      const code = readingProblem(error) ?? "";
      const known = ["name", "dueDate", "books", "duplicateBook", "unknownBook", "notFound"];
      if (code === "goalClosed" || code === "notFound") refreshReadings(queryClient);
      const message =
        known.includes(code) || code === "goalClosed"
          ? t(`studyGoals.errors.${code}`)
          : describeApiError(error, t("studyGoals.saveFailed"));
      setErrors({ [FIELD_OF[code] ?? "form"]: message });
    },
  });

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (sending.current) return;
    const found: Errors = {};
    if (!name.trim()) found.name = t("studyGoals.errors.name");
    if (!dueDate) found.dueDate = t("studyGoals.errors.dueDate");
    else if (dueDate < today && dueDate !== goal?.dueDate) found.dueDate = t("bookNumbers.duePast");
    // a goal whose readings were all removed may stay without a book
    if (picked.length === 0 && (!goal || goal.readings.length > 0))
      found.books = t("studyGoals.errors.books");
    setErrors(found);
    if (Object.keys(found).length > 0) return;
    sending.current = true;
    save.mutate();
  };

  const back = goal ? `/books/goals/${goal.id}` : "/books?tab=goals";
  return (
    <section className="mx-auto flex w-full max-w-3xl flex-col gap-4 md:p-4">
      <Link
        to={back}
        className="self-start text-accent underline pointer-coarse:-my-2.5 pointer-coarse:py-2.5"
      >
        ← {goal ? goal.name : t("studyGoals.title")}
      </Link>
      <div>
        <h1 className="text-2xl font-semibold">
          {t(goal ? "studyGoals.editTitle" : "studyGoals.new")}
        </h1>
        <p className="text-fg-muted">{t("studyGoals.formLead")}</p>
      </div>
      <form
        noValidate
        onSubmit={submit}
        className="flex flex-col gap-4 rounded-lg border border-border bg-surface p-4"
      >
        <div className="flex flex-col gap-1">
          <TextField
            label={t("studyGoals.name")}
            maxLength={MAX_GOAL_NAME}
            autoComplete="off"
            className="w-full"
            value={name}
            invalid={!!errors.name}
            onChange={(value) => {
              setName(value);
              setErrors((all) => ({ ...all, name: undefined }));
            }}
          />
          <p className="text-sm text-fg-muted">{t("studyGoals.nameHelp")}</p>
          <FormError message={errors.name ?? ""} />
        </div>
        <div className="flex flex-col items-start gap-1">
          <TextField
            type="date"
            label={t("bookNumbers.due")}
            min={today}
            value={dueDate}
            invalid={!!errors.dueDate}
            onChange={(value) => {
              setDueDate(value);
              setErrors((all) => ({ ...all, dueDate: undefined }));
            }}
          />
          <FormError message={errors.dueDate ?? ""} />
        </div>
        <div className="flex flex-col gap-1">
          <CreatablePicker
            touch
            label={t("studyGoals.booksTitle")}
            multiple
            sortable={false}
            max={MAX_GOAL_BOOKS}
            // the entries carry the own progress
            searchKey={`goalBooks-${user?.userId}`}
            search={search}
            placeholder={t("studyGoals.searchBook")}
            picked={picked}
            onChange={change}
            error={errors.books}
          />
          <p className="text-sm text-fg-muted">{t("studyGoals.booksHint")}</p>
        </div>
        <GoalSum picked={picked} dueDate={dueDate} />
        <FormError message={errors.form ?? ""} />
        <div className="flex flex-wrap gap-2">
          <Button
            className="pointer-coarse:min-h-11"
            type="submit"
            variant="primary"
            disabled={save.isPending}
          >
            {t(goal ? "studyGoals.save" : "studyGoals.create")}
          </Button>
          <Link
            to={back}
            className={`${buttonClasses({ variant: "ghost" })} pointer-coarse:min-h-11`}
          >
            {t("bookReading.cancel")}
          </Link>
        </div>
      </form>
    </section>
  );
}
