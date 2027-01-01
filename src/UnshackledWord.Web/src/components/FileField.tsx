import { type ChangeEvent, useId, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button, buttonClasses } from "./Button";
import { FormError } from "./FormError";

export interface FileFieldProps {
  label: string;
  /** `accept` of the file input, e.g. ".json,application/json". Filters the dialog only, it does not check the file. */
  accept: string;
  /** Largest file in bytes that is handed to `onChange`. */
  maxBytes: number;
  file: File | null;
  onChange: (file: File | null) => void;
  /** Error of the caller, e.g. a file with the wrong content. */
  error?: string;
  disabled?: boolean;
  /** On touch screens: buttons at least 44 px high. */
  touch?: boolean;
}

const KB = 1024;
const MB = KB * KB;

/** "48 KB", "1,5 MB"; rounded up, so a file over the limit never reads like the limit. */
function formatSize(bytes: number, language: string): string {
  const [unit, size] = bytes < MB ? (["KB", bytes / KB] as const) : (["MB", bytes / MB] as const);
  const rounded = unit === "KB" ? Math.ceil(size) : Math.ceil(size * 10) / 10;
  return `${new Intl.NumberFormat(language).format(rounded)} ${unit}`;
}

/** A button that opens the file dialog of the device, with the chosen file, the size limit and an error. */
export function FileField({
  label,
  accept,
  maxBytes,
  file,
  onChange,
  error,
  disabled = false,
  touch = false,
}: FileFieldProps) {
  const { t, i18n } = useTranslation();
  const id = useId();
  const input = useRef<HTMLInputElement>(null);
  // A refused file only counts as long as the caller's file is the one it was refused next to.
  const [refused, setRefused] = useState<{ size: number; next: File | null } | null>(null);
  const size = (bytes: number) => formatSize(bytes, i18n.language);
  const message =
    refused && refused.next === file
      ? t("fileField.tooLarge", { size: size(refused.size), max: size(maxBytes) })
      : (error ?? "");
  const touchClass = touch ? "pointer-coarse:min-h-11" : "";

  const pick = (event: ChangeEvent<HTMLInputElement>) => {
    const picked = event.target.files?.[0];
    // Emptied so that choosing the same file again fires `change` again.
    event.target.value = "";
    if (!picked) return;
    if (picked.size > maxBytes) {
      setRefused({ size: picked.size, next: file });
      return;
    }
    setRefused(null);
    onChange(picked);
  };

  const remove = () => {
    setRefused(null);
    onChange(null);
    // The remove button disappears with the file.
    input.current?.focus();
  };

  return (
    <div className="flex flex-col items-start gap-1 text-sm">
      <label id={`${id}-label`} htmlFor={id}>
        {label}
      </label>
      {file ? (
        <p id={`${id}-file`} className="break-all">
          <span className="font-medium">{file.name}</span>{" "}
          <span className="text-fg-muted">({size(file.size)})</span>
        </p>
      ) : null}
      <div className="flex flex-wrap items-center gap-2">
        <label
          className={`${buttonClasses()} focus-within:ring-2 focus-within:ring-accent ${disabled ? "cursor-not-allowed opacity-50" : "cursor-pointer"} ${touchClass}`}
        >
          <span id={`${id}-action`}>
            {file ? t("fileField.chooseOther") : t("fileField.choose")}
          </span>
          <input
            ref={input}
            id={id}
            type="file"
            accept={accept}
            disabled={disabled}
            className="sr-only"
            aria-labelledby={`${id}-label ${id}-action`}
            aria-describedby={[
              file ? `${id}-file` : "",
              `${id}-limit`,
              message ? `${id}-error` : "",
            ]
              .filter(Boolean)
              .join(" ")}
            aria-invalid={message ? true : undefined}
            onChange={pick}
          />
        </label>
        {file ? (
          <Button variant="ghost" disabled={disabled} className={touchClass} onClick={remove}>
            {t("fileField.remove")}
          </Button>
        ) : null}
      </div>
      <p id={`${id}-limit`} className="text-xs text-fg-muted">
        {t("fileField.limit", { size: size(maxBytes) })}
      </p>
      {message ? (
        <div id={`${id}-error`}>
          <FormError message={message} />
        </div>
      ) : null}
    </div>
  );
}
