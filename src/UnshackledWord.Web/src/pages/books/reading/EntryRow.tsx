import { type FormEvent, memo, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { readingsApi } from "@/lib/readings/api";
import { rangeLabel } from "@/lib/readings/format";
import { localToday } from "@/lib/readings/rules";
import type { EntryInput, Reading, ReadingEntry } from "@/lib/readings/types";
import { serverRangeErrors } from "./EntryForm";
import {
  PageRangeFields,
  type RangeDraft,
  type RangeErrors,
  useCheckRange,
} from "./PageRangeFields";
import { useEntrySave } from "./useEntrySave";

export interface EntryRowProps {
  entry: ReadingEntry;
  reading: Reading;
  /** Open reading only: entries of a closed one cannot be changed. */
  editable: boolean;
  editing: boolean;
  /** A write of another row runs. */
  busy: boolean;
  onEdit: (id: number) => void;
  /** `saved` is the entry as the server answered it; missing after "Abbrechen". */
  onClose: (id: number, saved?: ReadingEntry) => void;
  onDelete: (entry: ReadingEntry) => void;
}

/** One entry with "Ändern" and "Löschen", or its form. */
export const EntryRow = memo(function EntryRow({
  entry,
  reading,
  editable,
  editing,
  busy,
  onEdit,
  onClose,
  onDelete,
}: EntryRowProps) {
  const { t } = useTranslation();
  const name = rangeLabel(t, entry);
  if (editing && editable) {
    return (
      <li>
        <EntryEditForm entry={entry} reading={reading} name={name} onClose={onClose} />
      </li>
    );
  }
  const outside = entry.fromPage < reading.fromPage || entry.toPage > reading.toPage;
  return (
    <li className="flex min-h-11 flex-wrap items-center gap-2 border-t border-border pt-1">
      <span className="min-w-0 grow">
        {name}
        {outside && <span className="text-sm text-fg-muted"> {t("bookReading.outside")}</span>}
      </span>
      {editable && (
        <>
          <Button
            variant="ghost"
            size="sm"
            className="pointer-coarse:min-h-11"
            data-edit={entry.id}
            aria-label={t("bookReading.editNamed", { pages: name })}
            onClick={() => onEdit(entry.id)}
          >
            {t("bookReading.edit")}
          </Button>
          <Button
            variant="ghost"
            size="sm"
            className="pointer-coarse:min-h-11"
            disabled={busy}
            aria-label={t("bookReading.deleteNamed", { pages: name })}
            onClick={() => onDelete(entry)}
          >
            {t("bookReading.delete")}
          </Button>
        </>
      )}
    </li>
  );
});

function EntryEditForm({
  entry,
  reading,
  name,
  onClose,
}: {
  entry: ReadingEntry;
  reading: Reading;
  name: string;
  onClose: EntryRowProps["onClose"];
}) {
  const { t } = useTranslation();
  const check = useCheckRange(reading);
  const [draft, setDraft] = useState<RangeDraft>(() => ({
    from: String(entry.fromPage),
    to: String(entry.toPage),
    day: entry.readOn ?? localToday(),
    before: !entry.readOn,
  }));
  const [errors, setErrors] = useState<RangeErrors>({});
  const [failure, setFailure] = useState("");
  const { busy, save } = useEntrySave<EntryInput>(
    (input) => readingsApi.updateEntry(reading.id, entry.id, input),
    (saved) =>
      onClose(
        entry.id,
        saved.entries?.find((other) => other.id === entry.id),
      ),
    (code, message) => {
      const fields = serverRangeErrors(
        code,
        t("bookReading.errors.pages", { from: reading.fromPage, to: reading.toPage }),
        t("bookReading.errors.readOn"),
      );
      if (fields) setErrors(fields);
      else setFailure(message);
    },
  );
  const submit = (event: FormEvent) => {
    event.preventDefault();
    const result = check(draft);
    setErrors(result.errors);
    setFailure("");
    if (result.entry) save(result.entry);
  };
  return (
    <form
      noValidate
      onSubmit={submit}
      aria-label={t("bookReading.editNamed", { pages: name })}
      className="flex flex-col gap-4 rounded-lg border border-accent p-4 max-sm:-mx-2 max-sm:px-2"
    >
      <PageRangeFields
        draft={draft}
        errors={errors}
        onChange={(change) => {
          setDraft((current) => ({ ...current, ...change }));
          setErrors({});
          setFailure("");
        }}
      />
      <div className="flex flex-wrap items-center gap-2">
        <Button className="pointer-coarse:min-h-11" type="submit" variant="primary" disabled={busy}>
          {t("bookReading.saveEntry")}
        </Button>
        <Button
          className="pointer-coarse:min-h-11"
          variant="ghost"
          onClick={() => onClose(entry.id)}
        >
          {t("bookReading.cancel")}
        </Button>
        <FormError message={failure} />
      </div>
    </form>
  );
}
