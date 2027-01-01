import { useMutation } from "@tanstack/react-query";
import { type ReactNode, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { Button, buttonClasses } from "@/components/Button";
import { FileField } from "@/components/FileField";
import { FormError } from "@/components/FormError";

const TARGET = "pointer-coarse:min-h-11";
const focus = (element: HTMLElement | null) => element?.focus();

export interface ImportCardProps<R> {
  intro: string;
  fileLabel: string;
  maxBytes: number;
  /** With `preview` nothing is written. */
  send: (file: File, preview: boolean) => Promise<R>;
  errorText: (error: unknown, step: "preview" | "import") => string;
  /** One sentence on what the file would do. */
  heading: (preview: R) => string;
  /** Label of the import button, null if there is nothing to add. */
  action: (preview: R) => string | null;
  report: (result: R, done: boolean) => ReactNode;
  /** Where the last step leads. */
  finish: { to: string; label: string };
  /** After every try to write, also a failed one: the server may have written before the answer got lost. */
  onWritten: () => void;
}

/** "Import" in three steps in one card: choose a file, read the preview, import and read the result. */
export function ImportCard<R>({
  intro,
  fileLabel,
  maxBytes,
  send,
  errorText,
  heading,
  action,
  report,
  finish,
  onWritten,
}: ImportCardProps<R>) {
  const { t } = useTranslation();
  const [file, setFile] = useState<File | null>(null);
  // a second click must not write twice; `isPending` is told too late for that
  const writing = useRef(false);
  const preview = useMutation({ mutationFn: (chosen: File) => send(chosen, true) });
  const write = useMutation({
    mutationFn: (chosen: File) => send(chosen, false),
    onError: () => {
      writing.current = false;
    },
    onSettled: onWritten,
  });

  const choose = (chosen: File | null) => {
    writing.current = false;
    write.reset();
    preview.reset();
    setFile(chosen);
    if (chosen) preview.mutate(chosen);
  };
  const start = () => {
    if (!file || writing.current) return;
    writing.current = true;
    write.mutate(file);
  };

  const label = preview.data === undefined ? null : action(preview.data);
  return (
    <section
      aria-labelledby="import-heading"
      className="flex min-w-0 flex-col gap-3 rounded-lg border border-border bg-surface p-4"
    >
      <h2 id="import-heading" className="text-lg font-semibold">
        {t("fileTransfer.import")}
      </h2>
      {write.data !== undefined ? (
        <>
          <p ref={focus} tabIndex={-1} className="font-medium">
            {t("fileTransfer.done")}
          </p>
          {report(write.data, true)}
          <Link
            to={finish.to}
            className={`${buttonClasses({ variant: "primary" })} self-start ${TARGET}`}
          >
            {finish.label}
          </Link>
        </>
      ) : (
        <>
          <p>{intro}</p>
          <FileField
            touch
            label={fileLabel}
            accept=".json,application/json"
            maxBytes={maxBytes}
            file={file}
            onChange={choose}
            error={preview.error ? errorText(preview.error, "preview") : ""}
            disabled={write.isPending}
          />
          {preview.isPending && <p role="status">{t("fileTransfer.checking")}</p>}
          {preview.data !== undefined && (
            <>
              <h3 ref={focus} tabIndex={-1} className="font-semibold">
                {heading(preview.data)}
              </h3>
              {report(preview.data, false)}
              {label !== null && (
                <>
                  <FormError message={write.error ? errorText(write.error, "import") : ""} />
                  <Button
                    variant="primary"
                    className={`self-start ${TARGET}`}
                    disabled={write.isPending}
                    onClick={start}
                  >
                    {label}
                  </Button>
                  <p role="status" className="text-sm text-fg-muted">
                    {write.isPending ? t("fileTransfer.importing") : t("fileTransfer.notYet")}
                  </p>
                </>
              )}
            </>
          )}
        </>
      )}
    </section>
  );
}
