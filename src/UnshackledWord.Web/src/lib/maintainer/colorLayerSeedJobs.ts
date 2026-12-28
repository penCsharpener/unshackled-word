import { useMutation, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api";
import { type SeedJob, type SeedStatus, type SeedStepReport, seedKeys } from "./seedJobs";

const BASE = "/maintainer/colorLayers/seed";

/** Dry run of the import of the colour layers: the same counts as the import job, nothing written. */
export function fetchColorLayerSeedImportPreview(signal?: AbortSignal) {
  return api.get<SeedStepReport>(`${BASE}/import/preview`, signal);
}

/** Starts the job `colorLayersSeedExport` or `colorLayersSeedImport`, polled through `useSeedStatus`. */
export function useStartColorLayerSeedJob() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (operation: "export" | "import") =>
      api.post<SeedJob>(`${BASE}/${operation}`, undefined),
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
