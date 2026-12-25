import { memo, useId, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { Icon } from "@/components/Icon";
import { TextField } from "@/components/TextField";
import type { IsbnRow } from "@/lib/printLayouts/form";
import { checkIsbn, compactIsbn } from "@/lib/printLayouts/isbn";
import { PRINT_LAYOUT_LIMITS } from "@/lib/printLayouts/types";

/** The server's refusal of one ISBN, with the other edition of `isbnInUse` if the caller may see it. */
export interface IsbnRefusal {
  message: string;
  layoutId?: number;
  layoutName?: string;
}

interface FieldProps {
  row: IsbnRow;
  number: number;
  removable: boolean;
  refusal: IsbnRefusal | null;
  onChange: (key: number, value: string) => void;
  onRemove: (key: number) => void;
}

/** One ISBN with the feedback on its check digit: once the field is left, or as soon as 13 digits are typed. */
const IsbnField = memo(function IsbnField({
  row,
  number,
  removable,
  refusal,
  onChange,
  onRemove,
}: FieldProps) {
  const { t } = useTranslation();
  const id = useId();
  const [left, setLeft] = useState(row.value !== "");
  const length = compactIsbn(row.value).length;
  const check = length > 0 && (left || length === 13) ? checkIsbn(row.value) : null;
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
            label={t("printLayouts.isbn", { number })}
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
            aria-label={t("printLayouts.removeIsbn", { number })}
            title={t("printLayouts.removeIsbn", { number })}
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
            {refusal.layoutId !== undefined && (
              <Link
                to={`/print-layouts/${refusal.layoutId}`}
                className="text-accent hover:underline"
              >
                {t("printLayouts.openOther", { name: refusal.layoutName })}
              </Link>
            )}
          </>
        )}
        {local && (
          <p className="font-medium text-accent" aria-live="polite">
            {t(local === "checkDigit" ? "printLayouts.isbnWrongDigit" : "printLayouts.isbnShape")}
          </p>
        )}
        {!refusal && ok && (
          <p className="text-fg-muted" aria-live="polite">
            {compactIsbn(row.value).length === 10
              ? t("printLayouts.isbnOk10", { isbn: ok })
              : t("printLayouts.isbnOk")}
          </p>
        )}
      </div>
    </div>
  );
});

interface Props {
  rows: IsbnRow[];
  /** The row the server refused, with why. */
  refusedKey?: number;
  refusal: IsbnRefusal | null;
  /** An error about the ISBNs as a whole. */
  error: string;
  onChange: (key: number, value: string) => void;
  onAdd: () => void;
  onRemove: (key: number) => void;
}

export function IsbnFields({ rows, refusedKey, refusal, error, onChange, onAdd, onRemove }: Props) {
  const { t } = useTranslation();
  return (
    <fieldset className="flex flex-col gap-2">
      <legend className="mb-1 text-sm font-medium">{t("printLayouts.fields.isbns")}</legend>
      <p className="text-sm text-fg-muted">{t("printLayouts.help.isbns")}</p>
      {rows.map((row, index) => (
        <IsbnField
          key={row.key}
          row={row}
          number={index + 1}
          removable={rows.length > 1}
          refusal={row.key === refusedKey ? refusal : null}
          onChange={onChange}
          onRemove={onRemove}
        />
      ))}
      <FormError message={error} />
      <Button
        variant="secondary"
        size="sm"
        className="self-start"
        disabled={rows.length >= PRINT_LAYOUT_LIMITS.isbns}
        onClick={onAdd}
      >
        {t("printLayouts.addIsbn")}
      </Button>
    </fieldset>
  );
}
