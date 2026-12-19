import { queryOptions, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api";
import { type SeedJob, type SeedStatus, type SeedStepReport, seedKeys } from "./seedJobs";

export type GrammarFormsRunStatus = "running" | "succeeded" | "failed";

/** One row of `LemmaFormRebuilds` (roadmap 0037.1). */
export interface GrammarFormsRun {
  id: number;
  startedAt: string;
  finishedAt?: string;
  status: GrammarFormsRunStatus;
  groups?: number;
  rows?: number;
  /** Words without a paradigm group. */
  skipped?: number;
  error?: string;
}

export interface GrammarFormsCorpusCount {
  corpus: "nt" | "ot" | "lxx" | "added";
  status: "confirmed" | "proposed";
  rows: number;
}

/** `GET api/maintainer/grammar-forms/status`. */
export interface GrammarFormsStatus {
  /** The last runs, newest first. */
  runs: GrammarFormsRun[];
  groups: number;
  corpora: GrammarFormsCorpusCount[];
  running: boolean;
  job?: SeedJob;
}

export const grammarFormsKeys = { status: ["maintainer", "grammarForms"] as const };

const POLL_MS = 1000;

/** Status of the forms rebuild; polls once a second while a rebuild runs. */
export function useGrammarFormsStatus(enabled: boolean) {
  return useQuery(
    queryOptions({
      queryKey: grammarFormsKeys.status,
      queryFn: ({ signal }) =>
        api.get<GrammarFormsStatus>("/maintainer/grammar-forms/status", signal),
      enabled,
      refetchInterval: (query) => (query.state.data?.running ? POLL_MS : false),
    }),
  );
}

/** Starts a rebuild; the run is then followed through `useGrammarFormsStatus`. */
export function useStartGrammarFormsRebuild() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => api.post<{ job: SeedJob }>("/maintainer/grammar-forms/rebuild", undefined),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: grammarFormsKeys.status }),
  });
}

const ADDITIONS_SEED = "/maintainer/grammar-forms/additions/seed";

/** Dry run of the additions seed import (`counts` inserted, updated, unchanged, skipped, addedRows). */
export const grammarAdditionsSeedApi = {
  importPreview: (signal?: AbortSignal) =>
    api.get<SeedStepReport>(`${ADDITIONS_SEED}/import/preview`, signal),
};

/** Starts the seed export or import job of the added forms (operations `grammarAdditionsSeedExport` / `…Import`), polled through `useSeedStatus`. */
export function useStartGrammarAdditionsSeedJob() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (operation: "export" | "import") =>
      api.post<SeedJob>(`${ADDITIONS_SEED}/${operation}`, undefined),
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
