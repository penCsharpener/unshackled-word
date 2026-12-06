import { useMutation, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api";
import {
  type SeedJob,
  type SeedStatus,
  type SeedStepReport,
  seedKeys,
} from "@/lib/maintainer/seedJobs";

// Seed export and import of the word composition (roadmap 0034.14f): `api/maintainer/composition/seed/*`, Admin/Maintainer only.
// The jobs are polled through `useSeedStatus` like every seed job (operations `compositionSeedExport` / `compositionSeedImport`).

/** Dry run of the import (`GET .../seed/import/preview`): the step report with counts `inserted`, `updated`, `unchanged`, `keptHuman`, `skipped`, `unknownKeys`; `skipped: true` without seed files. */
export function fetchCompositionSeedImportPreview(signal?: AbortSignal) {
  return api.get<SeedStepReport>("/maintainer/composition/seed/import/preview", signal);
}

/** Starts the seed export or import job. */
export function useStartCompositionSeedJob() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (operation: "export" | "import") =>
      api.post<SeedJob>(`/maintainer/composition/seed/${operation}`, undefined),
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
