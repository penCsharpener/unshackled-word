import type { Ref } from "react";
import { useId } from "react";
import { useTranslation } from "react-i18next";
import { FormError } from "@/components/FormError";
import { TextField } from "@/components/TextField";
import { localToday, page } from "@/lib/readings/rules";
import type { EntryInput, Reading } from "@/lib/readings/types";

/** What is typed for one page range. */
export interface RangeDraft {
  from: string;
  to: string;
  day: string;
  before: boolean;
}

export type RangeErrors = Partial<Record<"from" | "to" | "day", string>>;

/** The errors of a draft as the sentences to show, or the entry to send. */
export function useCheckRange({ fromPage, toPage }: Reading) {
  const { t } = useTranslation();
  const outside = t("bookReading.errors.pages", { from: fromPage, to: toPage });
  const of = (value: string) => {
    if (!value.trim()) return t("bookReading.errors.pageMissing");
    const number = page(value);
    if (number === null) return t("bookReading.errors.pageDigits");
    return number < fromPage || number > toPage ? outside : "";
  };
  return (draft: RangeDraft): { errors: RangeErrors; entry?: EntryInput } => {
    const errors: RangeErrors = {};
    const from = of(draft.from);
    let to = of(draft.to);
    if (!from && !to && Number(draft.to) < Number(draft.from)) to = t("bookReading.errors.order");
    if (from) errors.from = from;
    if (to) errors.to = to;
    if (!draft.before) {
      if (!draft.day) errors.day = t("bookReading.errors.dayMissing");
      else if (draft.day > localToday()) errors.day = t("bookReading.errors.readOn");
    }
    if (Object.keys(errors).length > 0) return { errors };
    const pages = { fromPage: Number(draft.from), toPage: Number(draft.to) };
    return {
      errors,
      entry: draft.before ? { ...pages, before: true } : { ...pages, readOn: draft.day },
    };
  };
}

export interface PageRangeFieldsProps {
  draft: RangeDraft;
  errors: RangeErrors;
  onChange: (change: Partial<RangeDraft>) => void;
  toRef?: Ref<HTMLInputElement>;
}

/** A field with its error: one cell, or on a phone two of the surrounding grid. */
const CELL = "flex min-w-0 flex-col gap-1 max-sm:contents";
const ERROR = "empty:hidden max-sm:order-last max-sm:col-span-4";

/** "Von", "Bis", the date and "Vorher gelesen", for a new entry and for a change. */
export function PageRangeFields({ draft, errors, onChange, toRef }: PageRangeFieldsProps) {
  const { t } = useTranslation();
  const hint = useId();
  return (
    <>
      {/* on a phone all in one row, the errors below it: the button stays above the on-screen keyboard */}
      <div className="grid grid-cols-4 items-start gap-x-2 gap-y-1 sm:grid-cols-3 sm:gap-4">
        {(["from", "to"] as const).map((name) => (
          <div key={name} className={CELL}>
            <div className="min-w-0">
              <TextField
                required={false}
                touch
                inputMode="numeric"
                enterKeyHint="done"
                autoComplete="off"
                maxLength={5}
                className="w-full min-w-0"
                label={t(`bookReading.${name}`)}
                value={draft[name]}
                invalid={!!errors[name]}
                inputRef={name === "to" ? toRef : undefined}
                onChange={(value) => onChange({ [name]: value })}
              />
            </div>
            <div className={ERROR}>
              <FormError message={errors[name] ?? ""} />
            </div>
          </div>
        ))}
        <div className={CELL}>
          <div className="col-span-2 min-w-0">
            <TextField
              required={false}
              touch
              type="date"
              max={localToday()}
              disabled={draft.before}
              className="w-full min-w-0 disabled:opacity-50"
              label={t("bookReading.date")}
              value={draft.day}
              invalid={!!errors.day}
              onChange={(day) => onChange({ day })}
            />
          </div>
          <div className={ERROR}>
            <FormError message={errors.day ?? ""} />
          </div>
        </div>
      </div>
      <div className="flex flex-col gap-1">
        <label className="flex items-center gap-2 pointer-coarse:min-h-11">
          <input
            type="checkbox"
            className="pointer-coarse:size-5"
            checked={draft.before}
            aria-describedby={hint}
            onChange={(event) => onChange({ before: event.target.checked })}
          />
          {t("bookReading.before")}
        </label>
        <p id={hint} className="text-sm text-fg-muted">
          {t("bookReading.beforeHelp")}
        </p>
      </div>
    </>
  );
}
