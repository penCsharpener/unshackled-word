import type { AgentRun } from "@/lib/agent/types";
import { api } from "@/lib/api";

// Word composition agent runs (roadmap 0034.9): `api/maintainer/composition/runs`, Admin/Maintainer only.
// Mirrors `CompositionRunContracts.cs`; nulls are omitted by the API. Status and cost of a started run
// come from the agent run endpoints (`api/maintainer/agent-runs/{id}`).

const BASE = "/maintainer/composition/runs";

export type CompositionRunLanguage = "greek" | "hebrew" | "aramaic";

/** Range of a composition run: the unchecked entries of one lexicon language in a priority-rank range. */
export interface CompositionRunRange {
  language: CompositionRunLanguage;
  /** First rank (the API default is 1). */
  fromRank?: number;
  /** Last rank; without it the run goes to the end of the language, the limit still applies. */
  toRank?: number;
  /** At most this many entries (1..2000); omitted = up to 2000. */
  limit?: number;
  /** Entries per model call (1..200); omitted = 25. Stored on the run, so a resumed run keeps it. */
  batchSize?: number;
  /** Profile name of `AgentMapping:Profiles`. */
  profile: string;
  model?: string;
  /** Option "Geprüfte erneut prüfen": entries with a check row are asked too (never one with a human set); the answer is only a proposal. */
  includeChecked?: boolean;
}

/** Dry run of a composition run (`CompositionRunEstimateResponse`): calls no model and writes nothing. */
export interface CompositionRunEstimate {
  language: CompositionRunLanguage;
  profile: string;
  model: string;
  promptVersion: string;
  /** Entries the run would ask. */
  entries: number;
  /** Model calls of the run (entries / batch size, rounded up). */
  batches: number;
  batchSize: number;
  fromRank: number;
  toRank: number;
  estimatedInputTokens: number;
  estimatedOutputTokens: number;
  estimatedCostUsd: number;
  warnings: string[];
}

export type CompositionRunItemKind = "rejected" | "flagged";

/** One entry of the run report: the entries the maintainer should look at. */
export interface CompositionRunItem {
  /** Strong's key, e.g. `G0094`. */
  key: string;
  /** The lexicon word; empty when the key is no longer in the lexicon. */
  lemma: string;
  kind: CompositionRunItemKind;
  reason: string;
  /** The model's answer as short text, e.g. `links: prefix ἀ- + stem G1342`. */
  answer?: string;
}

export interface CompositionRunReport {
  runId: number;
  rejected: number;
  flagged: number;
  items: CompositionRunItem[];
}

/** `POST api/maintainer/composition/runs/estimate`; 404 when no entry in the range is left to ask. */
export function estimateCompositionRun(body: CompositionRunRange, signal?: AbortSignal) {
  return api.post<CompositionRunEstimate>(`${BASE}/estimate`, body, signal);
}

/** `POST api/maintainer/composition/runs`: starts the run in the background (202 with the run to poll). */
export function startCompositionRun(body: CompositionRunRange) {
  return api.post<AgentRun>(BASE, body);
}

/** `GET api/maintainer/composition/runs/{runId}/report`: rejected and flagged entries of the run. */
export function getCompositionRunReport(runId: number, signal?: AbortSignal) {
  return api.get<CompositionRunReport>(`${BASE}/${runId}/report`, signal);
}
