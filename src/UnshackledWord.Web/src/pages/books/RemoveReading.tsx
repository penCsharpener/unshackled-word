import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { ApiError, describeApiError } from "@/lib/api";
import { readingsApi, refreshReadings } from "@/lib/readings/api";
import { formatDay } from "@/lib/readings/format";
import type { Reading } from "@/lib/readings/types";
import { useStudyGoals } from "./goals/useStudyGoals";

/** The question before a reading is removed; it names what is lost. */
export function RemoveReading({
  reading,
  onClose,
  onRemoved,
}: {
  reading: Reading | null;
  onClose: () => void;
  onRemoved: () => void;
}) {
  const { t, i18n } = useTranslation();
  const queryClient = useQueryClient();
  const toast = useToast();
  const remove = useMutation({
    mutationFn: async ({ id }: Reading) => {
      try {
        await readingsApi.remove(id);
      } catch (error) {
        // gone already, which is what was asked for
        if (!(error instanceof ApiError && error.status === 404)) throw error;
      }
    },
    onSuccess: (_, removed) => {
      toast.show(t("bookReading.removed", { title: removed.book.title }));
      onRemoved();
      refreshReadings(queryClient);
    },
  });
  const close = () => {
    remove.reset();
    onClose();
  };
  const day = (value: string) => formatDay(value, i18n.language);
  return (
    <Dialog
      touch
      open={reading !== null}
      onClose={close}
      dismissible={!remove.isPending}
      title={t("bookReading.removeTitle")}
      footer={
        <>
          <Button className="pointer-coarse:min-h-11" disabled={remove.isPending} onClick={close}>
            {t("bookReading.cancel")}
          </Button>
          <Button
            className="pointer-coarse:min-h-11"
            variant="primary"
            disabled={remove.isPending}
            onClick={() => reading && remove.mutate(reading)}
          >
            {t("bookReading.remove")}
          </Button>
        </>
      }
    >
      {reading && (
        <div className="flex flex-col gap-3">
          <p>{t("bookReading.removeQuestion", { title: reading.book.title })}</p>
          <ul className="list-disc ps-5">
            <li>
              {t("bookReading.lostPages", {
                read: reading.numbers.pagesRead,
                count: reading.numbers.pagesTotal,
              })}
            </li>
            {reading.state !== "open" && reading.closedOn && (
              <li>{t(`bookReading.lost.${reading.state}`, { date: day(reading.closedOn) })}</li>
            )}
            {reading.dueDate && (
              <li>{t("bookReading.lost.due", { date: day(reading.dueDate) })}</li>
            )}
            <LostGoals readingId={reading.id} />
          </ul>
          <p>{t("bookReading.removeKeeps")}</p>
          <FormError
            message={
              remove.error ? describeApiError(remove.error, t("bookReading.removeFailed")) : ""
            }
          />
        </div>
      )}
    </Dialog>
  );
}

/** The study goals the book is taken out of too; asked for only while the question is open. */
function LostGoals({ readingId }: { readingId: number }) {
  const { t } = useTranslation();
  const { data, isError } = useStudyGoals();
  if (!data) return isError ? <li>{t("bookReading.lostGoalsUnknown")}</li> : null;
  const count = data.filter((goal) =>
    goal.readings.some((reading) => reading.readingId === readingId),
  ).length;
  return count > 0 ? <li>{t("bookReading.lostGoals", { count })}</li> : null;
}
