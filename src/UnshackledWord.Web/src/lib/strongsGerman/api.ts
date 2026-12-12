import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { AgentRun } from "@/lib/agent/types";
import { api } from "@/lib/api";
import {
  type SeedJob,
  type SeedStatus,
  type SeedStepReport,
  seedKeys,
} from "@/lib/maintainer/seedJobs";

// German texts of Strong's entries (roadmap 0036): `api/maintainer/strongs-german/*`, Admin/Maintainer only.
// Mirrors `StrongsGermanTranslateContracts.cs`; nulls are omitted by the API.

const BASE = "/maintainer/strongs-german";

/** The four texts of an entry: the STEP lexicon text and the three parts of the Open Scriptures dictionary row. */
export type StrongsGermanKind = "lexicon" | "derivation" | "strongsDef" | "kjvDef";

/** `kjvDef` is never translated (decision 0036.2). */
export const TRANSLATABLE_KINDS: readonly StrongsGermanKind[] = [
  "lexicon",
  "derivation",
  "strongsDef",
];

/** One stored German text (`StrongsGermanRowResponse`). */
export interface StrongsGermanRow {
  text: string;
  status: "approved" | "proposed";
  source: "ai" | "human";
  outdated: boolean;
  model?: string;
}

/** Approved and proposed row of one key and kind after an action. */
export interface StrongsGermanState {
  key: string;
  kind: StrongsGermanKind;
  approved?: StrongsGermanRow;
  proposed?: StrongsGermanRow;
}

export type StrongsGermanOutcome = "proposed" | "rejected" | "skipped";

export interface StrongsGermanTranslateItem {
  key: string;
  kind: StrongsGermanKind;
  outcome: StrongsGermanOutcome;
  reason?: string;
  state?: StrongsGermanState;
}

export interface StrongsGermanTranslateRequest {
  /** Strong's number of the page (H1254, G3004); the server finds the lexicon entry and the dictionary row. */
  strongs: string;
  kinds?: StrongsGermanKind[];
  profile: string;
  model?: string;
}

export interface StrongsGermanTranslateResponse {
  strongs: string;
  runId: number;
  profile: string;
  model: string;
  promptVersion: string;
  inputTokens: number;
  outputTokens: number;
  costUsd: number;
  items: StrongsGermanTranslateItem[];
}

/** Range of a bulk run: the most used entries without German text. */
export interface StrongsGermanRunRequest {
  /** Entries of the run, 1..500 (API default 100). */
  limit?: number;
  /** Entries a former run rejected are asked again. */
  includeRejected?: boolean;
  profile: string;
  model?: string;
}

export interface StrongsGermanRunEstimate {
  profile: string;
  model: string;
  promptVersion: string;
  entries: number;
  texts: number;
  estimatedInputTokens: number;
  estimatedOutputTokens: number;
  estimatedCostUsd: number;
  warnings: string[];
}

export interface StrongsGermanRunProposal {
  key: string;
  kind: StrongsGermanKind;
  text: string;
}

export interface StrongsGermanRunItem {
  key: string;
  kind: StrongsGermanKind;
  reason: string;
}

export interface StrongsGermanRunReport {
  runId: number;
  proposed: number;
  rejected: number;
  proposals: StrongsGermanRunProposal[];
  items: StrongsGermanRunItem[];
}

/** Counts of one kind or the total; mirrors `StrongsGermanProgressCounts`. */
export interface StrongsGermanProgressCounts {
  kind: Exclude<StrongsGermanKind, "kjvDef"> | "total";
  /** English text not empty (dictionary kinds per base key a lexicon entry refers to). */
  translatable: number;
  approved: number;
  /** AI done, awaiting review. */
  proposed: number;
  /** No row; a run's validator rejected it. */
  rejected: number;
  outstanding: number;
}

export interface StrongsGermanProgress {
  kinds: StrongsGermanProgressCounts[];
  total: StrongsGermanProgressCounts;
}

export const strongsGermanApi = {
  /** Progress per kind and in total. */
  progress: (signal?: AbortSignal) => api.get<StrongsGermanProgress>(`${BASE}/progress`, signal),
  /** One entry, synchronous: proposals for the accepted texts, rejected and skipped ones with a reason. */
  translate: (body: StrongsGermanTranslateRequest) =>
    api.post<StrongsGermanTranslateResponse>(`${BASE}/translate`, body),
  approve: (key: string, kind: StrongsGermanKind) =>
    api.post<StrongsGermanState>(`${BASE}/approve`, { key, kind }),
  reject: (key: string, kind: StrongsGermanKind) =>
    api.post<StrongsGermanState>(`${BASE}/reject`, { key, kind }),
  /** Saves a maintainer's text as approved human text. */
  edit: (key: string, kind: StrongsGermanKind, text: string) =>
    api.post<StrongsGermanState>(`${BASE}/edit`, { key, kind, text }),
  /** Dry run (no model, nothing written); 404 when no entry is left. */
  estimateRun: (body: StrongsGermanRunRequest, signal?: AbortSignal) =>
    api.post<StrongsGermanRunEstimate>(`${BASE}/runs/estimate`, body, signal),
  /** Starts the bulk run in the background; status and cost come from `maintainer/agent-runs/{id}`. */
  startRun: (body: StrongsGermanRunRequest) => api.post<AgentRun>(`${BASE}/runs`, body),
  runReport: (runId: number, signal?: AbortSignal) =>
    api.get<StrongsGermanRunReport>(`${BASE}/runs/${runId}/report`, signal),
  /** Dry run of the seed import: counts `inserted`, `updated`, `unchanged`, `keptHuman`, `proposalsInserted`, `proposalsKept`, `unknownKeys`. */
  seedImportPreview: (signal?: AbortSignal) =>
    api.get<SeedStepReport>(`${BASE}/seed/import/preview`, signal),
};

/** Starts the seed export or import job (operations `strongsGermanSeedExport` / `strongsGermanSeedImport`), polled through `useSeedStatus`. */
export function useStartStrongsGermanSeedJob() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (operation: "export" | "import") =>
      api.post<SeedJob>(`${BASE}/seed/${operation}`, undefined),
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
