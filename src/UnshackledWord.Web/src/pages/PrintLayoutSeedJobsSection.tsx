import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@/components/Button";
import { Dialog } from "@/components/Dialog";
import { FormError } from "@/components/FormError";
import {
  fetchPrintLayoutImportPreview,
  type PrintLayoutImportPreview,
  printLayoutSeedError,
  useStartPrintLayoutJob,
} from "@/lib/maintainer/printLayoutSeedJobs";
import { useSeedStatus } from "@/lib/maintainer/seedJobs";
import { printLayoutKeys } from "@/lib/printLayouts/api";

/**
 * Card "Druckausgaben" on the imports page (roadmap 0040.14f): imports `assets/seed/print-layouts`; what was changed here is kept
 * and listed. With "Exakt wie Datei" the preview's counts of what would be deleted are confirmed first. The report shows in the
 * page's job panel.
 */
export function PrintLayoutSeedJobsSection({ blocked }: { blocked: boolean }) {
  const { t } = useTranslation();
  const start = useStartPrintLayoutJob();
  const queryClient = useQueryClient();
  const job = useSeedStatus(true).data?.job;
  const [mirror, setMirror] = useState(false);
  const [checking, setChecking] = useState(false);
  const [previewError, setPreviewError] = useState<unknown>(null);
  const [preview, setPreview] = useState<PrintLayoutImportPreview>();

  // editions and their column starts are cached: a finished import must refetch them
  const importDone =
    job?.operation === "printLayoutsImport" && job.status === "succeeded" ? job.id : null;
  useEffect(() => {
    if (importDone) void queryClient.invalidateQueries({ queryKey: printLayoutKeys.all });
  }, [importDone, queryClient]);

  async function run() {
    setPreviewError(null);
    start.reset();
    if (!mirror) {
      start.mutate({ operation: "import", mirror: false });
      return;
    }
    setChecking(true);
    try {
      setPreview(await fetchPrintLayoutImportPreview());
    } catch (error) {
      setPreviewError(error);
    } finally {
      setChecking(false);
    }
  }

  function confirm() {
    setPreview(undefined);
    start.mutate({ operation: "import", mirror: true });
  }

  const error = start.error ?? previewError;
  const message = error
    ? printLayoutSeedError(error, t, t("imports.printLayouts.startFailed"))
    : "";

  return (
    <section
      aria-labelledby="print-layouts-card-title"
      className="flex flex-col gap-2 rounded-lg border border-border bg-surface p-4"
    >
      <h2 id="print-layouts-card-title" className="text-lg font-semibold">
        {t("imports.printLayouts.title")}
      </h2>
      <p>{t("imports.printLayouts.what")}</p>
      <p className="text-sm text-fg-muted">{t("imports.printLayouts.rules")}</p>
      <label className="flex items-center gap-2">
        <input
          type="checkbox"
          checked={mirror}
          disabled={blocked || checking}
          onChange={(event) => setMirror(event.target.checked)}
        />
        {t("imports.printLayouts.mirror")}
      </label>
      {mirror ? (
        <p role="note" className="text-sm font-medium text-accent">
          {t("imports.printLayouts.mirrorHint")}
        </p>
      ) : null}
      <FormError message={message} />
      <div className="flex flex-wrap gap-2 pt-1">
        <Button variant="primary" disabled={blocked || checking} onClick={() => void run()}>
          {t("imports.printLayouts.import")}
        </Button>
      </div>

      <Dialog
        open={preview !== undefined}
        onClose={() => setPreview(undefined)}
        title={t("imports.printLayouts.confirmTitle")}
        footer={
          <div className="flex justify-end gap-2">
            <Button variant="ghost" onClick={() => setPreview(undefined)}>
              {t("imports.printLayouts.cancel")}
            </Button>
            <Button variant="primary" onClick={confirm}>
              {t("imports.printLayouts.confirmRun")}
            </Button>
          </div>
        }
      >
        <div className="flex flex-col gap-2">
          <p>{t("imports.printLayouts.editions", { count: preview?.wouldDeleteEditions ?? 0 })}</p>
          <p>{t("imports.printLayouts.pages", { count: preview?.wouldDeletePages ?? 0 })}</p>
          <p className="text-sm text-fg-muted">
            {preview?.fileEditions === undefined
              ? t("imports.printLayouts.noFile")
              : t("imports.printLayouts.file", {
                  editions: preview.fileEditions,
                  pages: preview.filePages,
                })}
          </p>
        </div>
      </Dialog>
    </section>
  );
}
