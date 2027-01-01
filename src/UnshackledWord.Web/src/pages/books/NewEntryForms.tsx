import { useMutation } from "@tanstack/react-query";
import { type KeyboardEvent, type ReactNode, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import type { PickerCreateProps, PickerEntry } from "@/components/CreatablePicker";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { libraryApi, libraryProblem } from "@/lib/library/api";
import { authorEntry, publisherEntry, splitName } from "@/lib/library/form";
import {
  AuthorFields,
  authorValues,
  FIELD_CODES,
  PublisherFields,
  publisherValues,
  type EntryValues as Values,
} from "./EntryFields";

interface EntryFormProps extends PickerCreateProps {
  initial: Values;
  kind: "author" | "publisher";
  /** The fields; `invalid` names the refused one. */
  fields: (
    values: Values,
    set: (key: keyof Values, value: string) => void,
    invalid: keyof Values | null,
  ) => ReactNode;
  save: (values: Values) => Promise<PickerEntry>;
  /** The entry that already has this name, as typed. */
  existing: (id: number, values: Values) => PickerEntry;
}

/** The small form of a new author or publisher. It stands inside the book form, so it is no form of its own. */
function EntryForm({ initial, kind, fields, save, existing, onCreated, onCancel }: EntryFormProps) {
  const { t } = useTranslation();
  const root = useRef<HTMLDivElement>(null);
  const sending = useRef(false);
  const [values, setValues] = useState(initial);
  const [failure, setFailure] = useState<{
    message: string;
    field: keyof Values | null;
    existingId?: number;
  } | null>(null);

  const create = useMutation({
    mutationFn: save,
    onSuccess: onCreated,
    onError: (error, sent) => {
      const problem = libraryProblem(error);
      const exists = problem?.code === `${kind}Exists`;
      const field = problem ? (FIELD_CODES[problem.code] ?? null) : null;
      setFailure({
        message: exists
          ? t(`library.${kind}.exists`, {
              name: existing(problem.existingId ?? 0, sent).label,
            })
          : field && problem
            ? t(`library.errors.${problem.code}`)
            : describeApiError(error, t("library.entryFailed")),
        field: exists ? "name" : field,
        existingId: exists ? problem.existingId : undefined,
      });
    },
    onSettled: () => {
      sending.current = false;
    },
  });

  useEffect(() => {
    root.current?.querySelector("input")?.focus();
  }, []);
  useEffect(() => {
    if (failure) root.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [failure]);

  const set = (key: keyof Values, value: string) => {
    setValues((current) => ({ ...current, [key]: value }));
    setFailure(null);
  };
  const submit = () => {
    if (sending.current) return;
    if (!values.name.trim()) {
      setFailure({
        message: t(`library.errors.${kind === "author" ? "lastName" : "name"}`),
        field: "name",
      });
      return;
    }
    sending.current = true;
    setFailure(null);
    create.mutate(values);
  };
  const keyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    const inField = event.target instanceof HTMLInputElement;
    if (event.key === "Enter" && inField) {
      event.preventDefault();
      submit();
    } else if (event.key === "Escape") {
      event.preventDefault();
      onCancel();
    }
  };

  return (
    // biome-ignore lint/a11y/useSemanticElements: a fieldset would put its legend into the border
    <div
      ref={root}
      role="group"
      aria-label={t(`library.${kind}.create`)}
      onKeyDown={keyDown}
      className="mt-2 flex flex-col gap-3 rounded-lg border border-accent bg-surface-muted p-4"
    >
      <strong className="text-sm">{t(`library.${kind}.create`)}</strong>
      {fields(values, set, failure?.field ?? null)}
      <FormError message={failure?.message ?? ""} />
      {failure?.existingId !== undefined && (
        <Button
          size="sm"
          className="self-start pointer-coarse:min-h-11"
          onClick={() => onCreated(existing(failure.existingId as number, values))}
        >
          {t("library.pickExisting")}
        </Button>
      )}
      <div className="flex flex-wrap gap-2">
        <Button
          variant="primary"
          size="sm"
          className="pointer-coarse:min-h-11"
          disabled={create.isPending}
          onClick={submit}
        >
          {t(`library.${kind}.submit`)}
        </Button>
        <Button variant="ghost" size="sm" className="pointer-coarse:min-h-11" onClick={onCancel}>
          {t("library.cancel")}
        </Button>
      </div>
    </div>
  );
}

export function NewAuthorForm(props: PickerCreateProps) {
  const { lastName, firstName } = splitName(props.text);
  return (
    <EntryForm
      {...props}
      kind="author"
      initial={{ name: lastName, second: firstName, note: "" }}
      save={async (values) => authorEntry(await libraryApi.createAuthor(authorValues(values)))}
      existing={(id, values) => authorEntry({ id, ...authorValues(values) })}
      fields={(values, set, invalid) => (
        <AuthorFields values={values} set={set} invalid={invalid} touch />
      )}
    />
  );
}

export function NewPublisherForm(props: PickerCreateProps) {
  return (
    <EntryForm
      {...props}
      kind="publisher"
      initial={{ name: props.text, second: "", note: "" }}
      save={async (values) =>
        publisherEntry(await libraryApi.createPublisher(publisherValues(values)))
      }
      existing={(id, values) => publisherEntry({ id, ...publisherValues(values) })}
      fields={(values, set, invalid) => (
        <PublisherFields values={values} set={set} invalid={invalid} touch />
      )}
    />
  );
}
