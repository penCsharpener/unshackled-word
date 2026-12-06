import { api } from "@/lib/api";
import type { SeedJobResult } from "@/lib/maintainer/seedJobs";

// Vocab roots to composition sync (roadmap 0034.10): `api/maintainer/composition/vocab-sync`, Admin/Maintainer only.
// Mirrors `CompositionVocabSyncContracts.cs`; the job runs on the shared seed job runner (one seed or vocab job at a time).

export type CompositionSyncJobState = "running" | "succeeded" | "failed";

/** The running or last job (`SeedJobResponse`); the result holds one step report with counts and lists. */
export interface CompositionSyncJob {
  id: string;
  operation: string;
  kind: string;
  status: CompositionSyncJobState;
  startedAt: string;
  finishedAt?: string;
  log: string[];
  error?: string;
  result?: SeedJobResult;
}

/** `GET api/maintainer/composition/vocab-sync`: `job` is absent when none ran since the API started. */
export interface CompositionSyncStatus {
  job?: CompositionSyncJob;
}

export function getCompositionSyncStatus(signal?: AbortSignal) {
  return api.get<CompositionSyncStatus>("/maintainer/composition/vocab-sync", signal);
}

/** Starts the sync (202 with the job, 409 while another seed or vocab job runs); `dryRun` = preview, writes nothing. */
export function startCompositionSync(dryRun: boolean) {
  return api.post<CompositionSyncJob>("/maintainer/composition/vocab-sync", { dryRun });
}
