import { memo, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { Icon } from "@/components/Icon";
import { TextField } from "@/components/TextField";
import { checkIsbn, compactIsbn, type IsbnRow } from "@/lib/isbn";

/** Why one ISBN cannot be saved, with a link to whatever already holds it. */
export interface IsbnRefusal {
  message: string;
  link?: { to: string; label: string };
}

interface FieldProps {
  row: IsbnRow;
  number: number;
  removable: boolean;
  refusal: IsbnRefusal | undefined;
  showError: boolean;
  touch: boolean;
  onChange: (key: number, value: string) => void;
  onRemove: (key: number) => void;
}

/** One ISBN with the feedback on its check digit: once the field is left, or as soon as 13 digits are typed. */
const IsbnField = memo(function IsbnField({
  row,
  number,
  removable,
  refusal,
  showError,
  touch,
  onChange,
  onRemove,
}: FieldProps) {
  const { t } = useTranslation();
  const id = useId();
  const [left, setLeft] = useState(row.value !== "");
  const length = compactIsbn(row.value).length;
  const check = length > 0 && (left || showError || length === 13) ? checkIsbn(row.value) : null;
  const wrong = check && "error" in check ? check.error : null;
  const ok = check && "isbn13" in check ? check.isbn13 : null;
  // the server's answer replaces the check here
  const local = !refusal && wrong;

  return (
    <div className="flex flex-col gap-1">
      <div className="flex items-end gap-2">
        <div className="min-w-0 flex-1">
          <TextField
            required={false}
            size="sm"
            touch={touch}
            label={t("isbnFields.isbn", { number })}
            value={row.value}
            onChange={(value) => onChange(row.key, value)}
            onBlur={() => setLeft(true)}
            invalid={!!refusal || !!wrong}
            aria-describedby={id}
            autoComplete="off"
            className="w-full"
          />
        </div>
        {removable && (
          <Button
            variant="ghost"
            size="sm"
            className={touch ? "pointer-coarse:min-h-11 pointer-coarse:min-w-11" : ""}
            aria-label={t("isbnFields.removeIsbn", { number })}
            title={t("isbnFields.removeIsbn", { number })}
            onClick={() => onRemove(row.key)}
          >
            <Icon name="bin" />
          </Button>
        )}
      </div>
      <div id={id} className="text-sm">
        {refusal && (
          <>
            <FormError message={refusal.message} />
            {refusal.link && (
              <Link to={refusal.link.to} className="text-accent hover:underline">
                {refusal.link.label}
              </Link>
            )}
          </>
        )}
        {local && (
          <p className="font-medium text-accent" aria-live="polite">
            {t(local === "checkDigit" ? "isbnFields.isbnWrongDigit" : "isbnFields.isbnShape")}
          </p>
        )}
        {!refusal && ok && (
          <p className="text-fg-muted" aria-live="polite">
            {compactIsbn(row.value).length === 10
              ? t("isbnFields.isbnOk10", { isbn: ok })
              : t("isbnFields.isbnOk")}
          </p>
        )}
      </div>
    </div>
  );
});

export interface IsbnFieldsProps {
  legend: string;
  /** Keeps the legend for assistive tech only, e.g. under a heading of the same name. */
  legendHidden?: boolean;
  help: string;
  /** Most fields that can be added. */
  max: number;
  rows: readonly IsbnRow[];
  /** The refused rows by their key. */
  refusals?: ReadonlyMap<number, IsbnRefusal>;
  /** An error about the ISBNs as a whole. */
  error: string;
  /** Show the check digit feedback of fields not left yet, after a save attempt. */
  showErrors?: boolean;
  /** Fields and buttons of at least 44 px on touch screens, text of 16 px. */
  touch?: boolean;
  onChange: (key: number, value: string) => void;
  onAdd: () => void;
  onRemove: (key: number) => void;
}

/** One field per ISBN with the feedback on its check digit (editions of printed Bibles and library books). */
export const IsbnFields = memo(function IsbnFields({
  legend,
  legendHidden = false,
  help,
  max,
  rows,
  refusals,
  error,
  showErrors = false,
  touch = false,
  onChange,
  onAdd,
  onRemove,
}: IsbnFieldsProps) {
  const { t } = useTranslation();
  return (
    <fieldset className="flex flex-col gap-2">
      <legend className={legendHidden ? "sr-only" : "mb-1 text-sm font-medium"}>{legend}</legend>
      <p className="text-sm text-fg-muted">{help}</p>
      {rows.map((row, index) => (
        <IsbnField
          key={row.key}
          row={row}
          number={index + 1}
          removable={rows.length > 1}
          refusal={refusals?.get(row.key)}
          showError={showErrors}
          touch={touch}
          onChange={onChange}
          onRemove={onRemove}
        />
      ))}
      <FormError message={error} />
      <Button
        variant="secondary"
        size="sm"
        className={`self-start ${touch ? "pointer-coarse:min-h-11" : ""}`}
        disabled={rows.length >= max}
        onClick={onAdd}
      >
        {t("isbnFields.addIsbn")}
      </Button>
    </fieldset>
  );
});
