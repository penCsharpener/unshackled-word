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
const GLOSSES_SEED = "/maintainer/grammar-forms/glosses/seed";

/** Dry run of a Grammatik seed import (`counts` inserted, updated, unchanged, skipped). */
const seedPreview = (base: string) => (signal?: AbortSignal) =>
  api.get<SeedStepReport>(`${base}/import/preview`, signal);

/** Starts the seed export or import job (polled through `useSeedStatus`). */
function useStartSeedJob(base: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (operation: "export" | "import") =>
      api.post<SeedJob>(`${base}/${operation}`, undefined),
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

/** Dry run of the additions seed import (`counts` inserted, updated, unchanged, skipped, addedRows). */
export const grammarAdditionsSeedApi = { importPreview: seedPreview(ADDITIONS_SEED) };

/** Dry run of the form-gloss seed import (roadmap 0037.8). */
export const grammarGlossesSeedApi = { importPreview: seedPreview(GLOSSES_SEED) };

/** Starts the seed export or import job of the added forms (operations `grammarAdditionsSeedExport` / `…Import`). */
export const useStartGrammarAdditionsSeedJob = () => useStartSeedJob(ADDITIONS_SEED);

/** Starts the seed export or import job of the confirmed form glosses (operations `grammarGlossesSeedExport` / `…Import`). */
export const useStartGrammarGlossesSeedJob = () => useStartSeedJob(GLOSSES_SEED);
