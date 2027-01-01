import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type RefObject, useCallback, useRef } from "react";
import { useTranslation } from "react-i18next";
import { useToast } from "@/components/Toast";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { readingProblem, readingsApi, refreshReadings, storeReading } from "@/lib/readings/api";
import type { Reading, ReadingState } from "@/lib/readings/types";

/**
 * Where the focus goes after an action: the control that appears then takes it and clears the request. `to` is "Bis" of
 * the form for a page range.
 */
export type FocusRequest = RefObject<"to" | "reopen" | null>;

interface Action {
  run: () => Promise<Reading>;
  message: string;
  focus: "to" | "reopen" | null;
}

/**
 * Start, mark as read, give up, reopen and change of the own pages. One request at a time: a second "mark as read"
 * would store a second reading.
 */
export function useReadingActions(bookId: number, focus: FocusRequest) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();
  const sending = useRef(false);
  const { mutate, isPending } = useMutation({
    mutationFn: ({ run }: Action) => run(),
    onSuccess: (reading, action) => {
      focus.current = action.focus;
      storeReading(queryClient, reading, user?.userId);
      toast.show(action.message);
    },
    onError: (error) => {
      const code = readingProblem(error);
      toast.show(
        code === "openReadingExists" || code === "readingClosed" || code === "notFound"
          ? t(`bookReading.errors.${code}`)
          : describeApiError(error, t("bookReading.saveFailed")),
        "error",
      );
      // the page was behind
      refreshReadings(queryClient);
    },
    onSettled: () => {
      sending.current = false;
    },
  });

  const send = useCallback(
    (action: Action) => {
      if (sending.current) return;
      sending.current = true;
      mutate(action);
    },
    [mutate],
  );

  const create = useCallback(
    (state: "open" | "finished") =>
      send({
        run: () => readingsApi.create({ bookId, state }),
        message: t(state === "open" ? "bookReading.started" : "bookReading.markedRead"),
        focus: state === "open" ? "to" : "reopen",
      }),
    [send, bookId, t],
  );

  /** The whole reading goes along: what is not sent is removed. */
  const change = useCallback(
    (
      reading: Reading,
      to: { state?: ReadingState; fromPage?: number; toPage?: number; dueDate?: string },
      message: string,
      focusOn: Action["focus"],
    ) =>
      send({
        run: () =>
          readingsApi.update(reading.id, {
            fromPage: reading.fromPage,
            toPage: reading.toPage,
            dueDate: reading.dueDate,
            state: reading.state,
            ...to,
          }),
        message,
        focus: focusOn,
      }),
    [send],
  );

  return { busy: isPending, create, change };
}

export type ReadingActions = ReturnType<typeof useReadingActions>;
