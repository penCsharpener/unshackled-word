import { type FormEvent, useEffect, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { TextField } from "@/components/TextField";
import { localToday } from "@/lib/readings/rules";
import type { Reading } from "@/lib/readings/types";
import { NumbersBlock } from "../NumbersBlock";
import type { ReadingActions } from "./useReadingActions";

/** The numbers of an open book with its due date: set, change, remove. Typing renders only the form. */
export function OpenNumbers({
  reading,
  change,
  busy,
}: {
  reading: Reading;
  change: ReadingActions["change"];
  busy: boolean;
}) {
  const { t } = useTranslation();
  const [editing, setEditing] = useState(false);
  const button = useRef<HTMLButtonElement>(null);
  const wasEditing = useRef(false);

  useEffect(() => {
    if (wasEditing.current && !editing) button.current?.focus();
    wasEditing.current = editing;
  }, [editing]);
  // saved or removed: the new date is there
  // biome-ignore lint/correctness/useExhaustiveDependencies: closes on a new date only
  useEffect(() => setEditing(false), [reading.dueDate]);

  return (
    <NumbersBlock
      numbers={reading.numbers}
      dueAction={
        !editing && (
          <Button
            ref={button}
            size="sm"
            className="pointer-coarse:min-h-11"
            onClick={() => setEditing(true)}
          >
            {t(reading.dueDate ? "bookNumbers.changeDue" : "bookNumbers.setDue")}
          </Button>
        )
      }
      dueForm={
        editing && (
          <DueForm
            reading={reading}
            change={change}
            busy={busy}
            onClose={() => setEditing(false)}
          />
        )
      }
    />
  );
}

function DueForm({
  reading,
  change,
  busy,
  onClose,
}: {
  reading: Reading;
  change: ReadingActions["change"];
  busy: boolean;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [value, setValue] = useState(reading.dueDate ?? "");
  const [error, setError] = useState("");
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (!value) return setError(t("bookNumbers.dueMissing"));
    if (value === reading.dueDate) return onClose();
    if (value < localToday()) return setError(t("bookNumbers.duePast"));
    change(reading, { dueDate: value }, t("bookNumbers.dueSaved"), null);
  };
  return (
    <form noValidate onSubmit={submit} className="flex flex-col items-start gap-3">
      <TextField
        type="date"
        autoFocus
        required={false}
        min={localToday()}
        label={t("bookNumbers.due")}
        value={value}
        invalid={!!error}
        onChange={(next) => {
          setValue(next);
          setError("");
        }}
      />
      <p className="text-sm text-fg-muted">{t("bookNumbers.dueHelp")}</p>
      <FormError message={error} />
      <div className="flex flex-wrap gap-2">
        <Button className="pointer-coarse:min-h-11" type="submit" variant="primary" disabled={busy}>
          {t("bookNumbers.saveDue")}
        </Button>
        {reading.dueDate && (
          <Button
            className="pointer-coarse:min-h-11"
            disabled={busy}
            onClick={() =>
              change(reading, { dueDate: undefined }, t("bookNumbers.dueRemoved"), null)
            }
          >
            {t("bookNumbers.removeDue")}
          </Button>
        )}
        <Button className="pointer-coarse:min-h-11" variant="ghost" onClick={onClose}>
          {t("bookReading.cancel")}
        </Button>
      </div>
    </form>
  );
}
