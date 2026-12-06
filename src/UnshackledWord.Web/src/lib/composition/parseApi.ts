import { api } from "@/lib/api";
import type { CompositionSyncJob } from "./vocabSyncApi";

// Text re-parse of the word composition (roadmap 0034.14f): `api/maintainer/composition/parse`, Admin/Maintainer only.
// Mirrors `CompositionCoverageContracts.cs`; the job runs on the shared seed job runner (one seed or vocab job at a time).

export type { CompositionSyncJob as CompositionParseJob };

/** `GET api/maintainer/composition/parse`: `job` is absent when none ran since the API started. */
export interface CompositionParseStatus {
  job?: CompositionSyncJob;
}

export function getCompositionParseStatus(signal?: AbortSignal) {
  return api.get<CompositionParseStatus>("/maintainer/composition/parse", signal);
}

/** Starts the parse (202 with the job, 409 while another seed or vocab job runs); `dryRun` = preview, writes nothing. */
export function startCompositionParse(dryRun: boolean) {
  return api.post<CompositionSyncJob>("/maintainer/composition/parse", { dryRun });
}
