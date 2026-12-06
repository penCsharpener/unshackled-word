import { api } from "@/lib/api";
import type { CompositionSyncJob } from "./vocabSyncApi";

// Composition to vocab roots write-back (roadmap 0034.11f): `api/maintainer/composition/to-vocab`, Admin/Maintainer only.
// Mirrors `CompositionVocabSyncContracts.cs`; the job runs on the shared seed job runner (one seed or vocab job at a time).

export type { CompositionSyncJob as CompositionWriteBackJob };

/** `GET api/maintainer/composition/to-vocab`: `job` is absent when none ran since the API started. */
export interface CompositionWriteBackStatus {
  job?: CompositionSyncJob;
}

/** What the job does with one key. */
export type WriteBackAction = "insert" | "replace" | "conflict" | "skip";

/** One line of the preview or result list (a JSON item of the step report, `CompositionVocabWriteBack.WriteBackRow`). */
export interface WriteBackRow {
  key: string;
  entryId: number;
  word: string;
  action: WriteBackAction;
  source: string;
  before?: string;
  after?: string;
  reason?: string;
}

export function getCompositionWriteBackStatus(signal?: AbortSignal) {
  return api.get<CompositionWriteBackStatus>("/maintainer/composition/to-vocab", signal);
}

/** Starts the write-back (202 with the job, 409 while another seed or vocab job runs); `dryRun` = preview, writes nothing. */
export function startCompositionWriteBack(dryRun: boolean) {
  return api.post<CompositionSyncJob>("/maintainer/composition/to-vocab", { dryRun });
}

/** Reads the JSON items of a report list; an item that is not a row is dropped. */
export function parseWriteBackRows(items: string[] | undefined): WriteBackRow[] {
  const rows: WriteBackRow[] = [];
  for (const item of items ?? []) {
    try {
      const row = JSON.parse(item) as WriteBackRow;
      if (typeof row.key === "string" && typeof row.entryId === "number") rows.push(row);
    } catch {
      // not a row of ours
    }
  }
  return rows;
}
