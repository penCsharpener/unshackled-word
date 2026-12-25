import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { ApiError, api, describeApiError } from "@/lib/api";
import { type SeedJob, type SeedStatus, seedKeys } from "./seedJobs";

/** Dry run of the import of the printed editions with "Exakt wie Datei" (roadmap 0040.14). The file counts are missing without the files. */
export interface PrintLayoutImportPreview {
  wouldDeleteEditions: number;
  wouldDeletePages: number;
  fileEditions?: number;
  filePages?: number;
}

export function fetchPrintLayoutImportPreview(signal?: AbortSignal) {
  return api.get<PrintLayoutImportPreview>("/maintainer/print-layouts/import/preview", signal);
}

export type PrintLayoutJobRequest =
  { operation: "export" } | { operation: "import"; mirror: boolean };

/** Starts the export or import job of `assets/seed/print-layouts`; the job is then polled through `useSeedStatus`. */
export function useStartPrintLayoutJob() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: PrintLayoutJobRequest) =>
      request.operation === "export"
        ? api.post<SeedJob>("/maintainer/print-layouts/export", undefined)
        : api.post<SeedJob>("/maintainer/print-layouts/import", { mirror: request.mirror }),
    onSuccess: (job) => {
      queryClient.setQueryData<SeedStatus>(seedKeys.status, (previous) => ({
        imports: previous?.imports ?? [],
        assetsProblem: previous?.assetsProblem,
        job,
      }));
      return queryClient.invalidateQueries({ queryKey: seedKeys.status });
    },
  });
}

/** 409: another job runs. 422: the assets folder is not there. */
export function printLayoutSeedError(error: unknown, t: TFunction, fallback: string): string {
  if (error instanceof ApiError && error.status === 409) return t("maintainer.seedJobs.busy");
  if (error instanceof ApiError && error.status === 422) return t("imports.printLayouts.noAssets");
  return describeApiError(error, fallback);
}
