import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useRef } from "react";
import { useTranslation } from "react-i18next";
import { describeApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { readingProblem, refreshReadings, storeReading } from "@/lib/readings/api";
import type { Reading } from "@/lib/readings/types";

/**
 * One write of the entries at a time, its answer put on screen. `fail` gets the code of the server and the sentence
 * for it.
 */
export function useEntrySave<T>(
  write: (input: T) => Promise<Reading>,
  done: (reading: Reading, input: T) => void,
  fail: (code: string | undefined, message: string) => void,
) {
  const { t } = useTranslation();
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const sending = useRef(false);
  const mutation = useMutation({
    mutationFn: write,
    onSuccess: (reading, input) => {
      storeReading(queryClient, reading, user?.userId);
      done(reading, input);
    },
    onError: (error) => {
      const code = readingProblem(error);
      const gone = code === "readingClosed" || code === "notFound";
      if (gone) refreshReadings(queryClient);
      fail(
        code,
        gone
          ? t(`bookReading.errors.${code}`)
          : describeApiError(error, t("bookReading.saveFailed")),
      );
    },
    onSettled: () => {
      sending.current = false;
    },
  });
  return {
    busy: mutation.isPending,
    save: (input: T) => {
      if (sending.current) return;
      sending.current = true;
      mutation.mutate(input);
    },
  };
}
