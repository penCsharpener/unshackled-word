import { useMutation } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { FormError } from "@/components/FormError";
import { describeApiError } from "@/lib/api";
import { saveBlob } from "@/lib/download";

/** "Export": what the file holds and the button that downloads it. */
export function ExportCard({
  intro,
  hint,
  action,
  download,
  errorText,
  empty,
  disabled = false,
}: {
  intro: string;
  hint: string;
  action: string;
  download: () => Promise<{ blob: Blob; fileName: string }>;
  /** Own sentence for a refusal of the server; the general one if it has none. */
  errorText?: (error: unknown) => string | undefined;
  /** Set if there is nothing to export: this sentence stands instead of the button. */
  empty?: string;
  disabled?: boolean;
}) {
  const { t } = useTranslation();
  const save = useMutation({
    mutationFn: download,
    onSuccess: ({ blob, fileName }) => saveBlob(blob, fileName),
  });
  return (
    <section
      aria-labelledby="export-heading"
      className="flex min-w-0 flex-col items-start gap-3 rounded-lg border border-border bg-surface p-4"
    >
      <h2 id="export-heading" className="text-lg font-semibold">
        {t("fileTransfer.export")}
      </h2>
      <p>{intro}</p>
      <p className="text-sm text-fg-muted">{hint}</p>
      {empty ? (
        <p className="font-medium">{empty}</p>
      ) : (
        <Button
          variant="primary"
          className="pointer-coarse:min-h-11"
          disabled={disabled || save.isPending}
          onClick={() => save.mutate()}
        >
          {action}
        </Button>
      )}
      <p role="status" className="text-sm break-all">
        {save.data ? t("fileTransfer.downloaded", { name: save.data.fileName }) : ""}
      </p>
      <FormError
        message={
          save.error
            ? (errorText?.(save.error) ??
              describeApiError(save.error, t("fileTransfer.downloadFailed")))
            : ""
        }
      />
    </section>
  );
}
