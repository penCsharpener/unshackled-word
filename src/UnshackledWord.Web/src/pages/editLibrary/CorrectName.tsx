import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { PickerEntry } from "@/components/CreatablePicker";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import { useToast } from "@/components/Toast";
import { ApiError, describeApiError } from "@/lib/api";
import { libraryApi, libraryProblem } from "@/lib/library/api";
import { authorName } from "@/lib/library/form";
import { refreshLibrary } from "@/lib/library/refresh";
import type { Author, Publisher } from "@/lib/library/types";
import {
  AuthorFields,
  authorValues,
  type EntryValues,
  FIELD_CODES,
  PublisherFields,
  publisherValues,
} from "../books/EntryFields";

interface CorrectNameProps {
  entry: Author | Publisher;
  onClose: () => void;
  /** The corrected name belongs to `other` already. */
  onMerge: (other: PickerEntry) => void;
}

interface Failure {
  message: string;
  field: keyof EntryValues | null;
  other?: PickerEntry;
}

/** "Korrigieren" of an author or publisher, with the fields of the small create form. Mounted while open. */
export function CorrectName({ entry, onClose, onMerge }: CorrectNameProps) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const toast = useToast();
  const formId = useId();
  const kind = "name" in entry ? "publisher" : "author";
  const [values, setValues] = useState<EntryValues>(() =>
    "name" in entry
      ? { name: entry.name, second: entry.place ?? "", note: "" }
      : { name: entry.lastName, second: entry.firstName ?? "", note: entry.note ?? "" },
  );
  const [failure, setFailure] = useState<Failure | null>(null);

  /** The entry with the typed name, as far as it is known here. */
  const existing = (id: number, sent: EntryValues): PickerEntry => {
    if (kind === "publisher") return { id, label: publisherValues(sent).name };
    const author = authorValues(sent);
    return { id, label: authorName(author), detail: author.note };
  };

  const gone = () => {
    toast.show(t("library.manage.gone"));
    refreshLibrary(queryClient);
    onClose();
  };
  const save = useMutation({
    mutationFn: async (sent: EntryValues) => {
      if (kind === "publisher") await libraryApi.updatePublisher(entry.id, publisherValues(sent));
      else await libraryApi.updateAuthor(entry.id, authorValues(sent));
    },
    onSuccess: (_, sent) => {
      toast.show(t("library.saved", { title: existing(entry.id, sent).label }));
      refreshLibrary(queryClient);
      onClose();
    },
    onError: (error, sent) => {
      if (error instanceof ApiError && error.status === 404) {
        gone();
        return;
      }
      const problem = libraryProblem(error);
      if (problem?.code === `${kind}Exists` && problem.existingId !== undefined) {
        const other = existing(problem.existingId, sent);
        setFailure({
          message: t("library.manage.exists", { name: other.label }),
          field: "name",
          other,
        });
        return;
      }
      const field = problem ? (FIELD_CODES[problem.code] ?? null) : null;
      setFailure({
        message:
          field && problem
            ? t(`library.errors.${problem.code}`)
            : describeApiError(error, t("library.manage.saveFailed")),
        field,
      });
    },
  });

  const set = (key: keyof EntryValues, value: string) => {
    setValues((current) => ({ ...current, [key]: value }));
    setFailure(null);
  };
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (save.isPending) return;
    if (!values.name.trim()) {
      setFailure({
        message: t(`library.errors.${kind === "author" ? "lastName" : "name"}`),
        field: "name",
      });
      return;
    }
    setFailure(null);
    save.mutate(values);
  };

  const Fields = kind === "author" ? AuthorFields : PublisherFields;
  const other = failure?.other;
  return (
    <Dialog
      open
      onClose={onClose}
      dismissible={!save.isPending}
      title={t(`library.manage.correctTitle.${kind}`)}
      footer={
        <>
          <Button disabled={save.isPending} onClick={onClose}>
            {t("library.cancel")}
          </Button>
          <Button type="submit" form={formId} variant="primary" disabled={save.isPending}>
            {t("library.manage.save")}
          </Button>
        </>
      }
    >
      <form id={formId} noValidate onSubmit={submit} className="flex flex-col gap-3">
        <Fields values={values} set={set} invalid={failure?.field ?? null} />
        <FormError message={failure?.message ?? ""} />
        {other && (
          <Button size="sm" className="self-start" onClick={() => onMerge(other)}>
            {t("library.manage.mergeInto", { name: other.label })}
          </Button>
        )}
      </form>
    </Dialog>
  );
}
