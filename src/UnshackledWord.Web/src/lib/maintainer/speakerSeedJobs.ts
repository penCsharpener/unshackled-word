import { useMutation, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api";
import { type SeedJob, type SeedStatus, type SeedStepReport, seedKeys } from "./seedJobs";

const BASE = "/maintainer/speakers/seed";

/** Dry run of the seed import of the own speaker layer: the same counts as the import job, nothing written. */
export function fetchSpeakerTagSeedImportPreview(signal?: AbortSignal) {
  return api.get<SeedStepReport>(`${BASE}/import/preview`, signal);
}

/** Starts the job `speakerTagsSeedExport` or `speakerTagsSeedImport`, polled through `useSeedStatus`. */
export function useStartSpeakerTagSeedJob() {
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
