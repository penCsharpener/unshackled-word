import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useCallback, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { CreatablePicker, type PickerEntry } from "@/components/CreatablePicker";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { ApiError, describeApiError } from "@/lib/api";
import { libraryApi, libraryKeys, libraryProblem } from "@/lib/library/api";
import { refreshLibrary } from "@/lib/library/refresh";
import type { EntryKind, MergePreview } from "@/lib/library/types";
import { searchEntries } from "./entries";

const REFUSALS = ["pagesDiffer", "bothReading"];

const fullName = ({ label, detail }: PickerEntry) => (detail ? `${label} (${detail})` : label);

interface MergeDialogProps {
  kind: EntryKind;
  /** The entry the merge was started on; it disappears unless swapped. */
  subject: PickerEntry;
  /** Already picked, e.g. the entry that has the corrected name. */
  initialOther?: PickerEntry;
  onClose: () => void;
}

/** "Zusammenführen": pick the other entry, see what disappears, remains and moves, then confirm. Mounted while open. */
export function MergeDialog({ kind, subject, initialOther, onClose }: MergeDialogProps) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const toast = useToast();
  const [picked, setPicked] = useState<PickerEntry[]>(initialOther ? [initialOther] : []);
  const [swapped, setSwapped] = useState(false);
  const other = picked[0];
  const gone = other && swapped ? other : subject;
  const remains = other && (swapped ? subject : other);

  const search = useCallback(
    async (query: string, signal?: AbortSignal) =>
      (await searchEntries(kind, query, signal)).filter((entry) => entry.id !== subject.id),
    [kind, subject.id],
  );
  const preview = useQuery({
    queryKey: libraryKeys.mergePreview(kind, gone.id, remains?.id ?? 0),
    queryFn: ({ signal }) => libraryApi.mergePreview(kind, gone.id, remains?.id ?? 0, signal),
    enabled: !!remains,
    // counted anew every time: the confirm button must never rest on old numbers
    gcTime: 0,
  });
  const merge = useMutation({
    mutationFn: (pair: { gone: PickerEntry; remains: PickerEntry }) =>
      libraryApi.merge(kind, pair.gone.id, pair.remains.id),
    onSuccess: (_, pair) => {
      toast.show(
        t("library.manage.merged", { gone: pair.gone.label, remains: pair.remains.label }),
      );
      if (kind === "books") {
        queryClient.removeQueries({ queryKey: libraryKeys.book(pair.gone.id) });
      }
      refreshLibrary(queryClient);
      onClose();
    },
    onError: () => {
      // the state changed under the dialog: count again and show the list as it is now
      void preview.refetch();
      refreshLibrary(queryClient);
    },
  });

  const refusal = preview.data?.code;
  const failure = merge.error ?? preview.error;
  const code = libraryProblem(merge.error)?.code;
  const isGone = failure instanceof ApiError && failure.status === 404;
  const error =
    !remains || refusal
      ? ""
      : isGone
        ? t("library.manage.gone")
        : code && REFUSALS.includes(code)
          ? t(`library.manage.refused.${code}`)
          : failure
            ? describeApiError(failure, t("library.manage.mergeFailed"))
            : "";
  const blocked =
    !remains || preview.isFetching || !preview.data || !!refusal || merge.isPending || isGone;

  const change = (next: PickerEntry[]) => {
    setPicked(next);
    setSwapped(false);
    merge.reset();
  };

  return (
    <Dialog
      open
      size="lg"
      onClose={onClose}
      dismissible={!merge.isPending}
      title={t(`library.manage.mergeTitle.${kind}`)}
      footer={
        <>
          <Button disabled={merge.isPending} onClick={onClose}>
            {t("library.cancel")}
          </Button>
          <Button
            variant="primary"
            disabled={blocked}
            onClick={() => remains && merge.mutate({ gone, remains })}
          >
            {t(`library.manage.confirm.${kind}`)}
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-3">
        <p>{t("library.manage.mergeIntro", { name: fullName(subject) })}</p>
        <CreatablePicker
          label={t("library.manage.mergeWith")}
          picked={picked}
          onChange={change}
          searchKey={`merge-${kind}-${subject.id}`}
          search={search}
        />
        {remains && (
          <>
            <dl className="flex flex-col gap-2 rounded-lg border border-border bg-surface-muted p-3">
              <div>
                <dt className="text-sm text-fg-muted">{t("library.manage.disappears")}</dt>
                <dd className="font-semibold">{fullName(gone)}</dd>
              </div>
              <div>
                <dt className="text-sm text-fg-muted">{t("library.manage.remains")}</dt>
                <dd className="font-semibold">{fullName(remains)}</dd>
              </div>
            </dl>
            <Button
              size="sm"
              className="self-start"
              disabled={merge.isPending}
              onClick={() => {
                setSwapped(!swapped);
                merge.reset();
              }}
            >
              {t("library.manage.swap")}
            </Button>
            {preview.isFetching && <p className="text-fg-muted">{t("library.manage.checking")}</p>}
            {!preview.isFetching && refusal && (
              <FormError
                message={t(
                  REFUSALS.includes(refusal)
                    ? `library.manage.refused.${refusal}`
                    : "library.manage.mergeFailed",
                )}
              />
            )}
            {!preview.isFetching && preview.data && !refusal && (
              <>
                <Moves kind={kind} preview={preview.data} />
                <p className="font-medium">{t("library.manage.noUndo")}</p>
              </>
            )}
          </>
        )}
        <FormError message={error} />
      </div>
    </Dialog>
  );
}

function Moves({ kind, preview }: { kind: EntryKind; preview: MergePreview }) {
  const { t } = useTranslation();
  if (kind !== "books") {
    return <p>{t("library.manage.movesBooks", { count: preview.books ?? 0 })}</p>;
  }
  return (
    <div>
      <p>{t("library.manage.moves")}</p>
      <ul className="list-disc ps-5">
        <li>{t("library.manage.readings", { count: preview.readings ?? 0 })}</li>
        <li>{t("library.manage.notes", { count: preview.notes ?? 0 })}</li>
        <li>{t("library.manage.isbns", { count: preview.isbns ?? 0 })}</li>
      </ul>
    </div>
  );
}
