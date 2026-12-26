import { queryOptions } from "@tanstack/react-query";
import { createAgentChoiceStore } from "@/lib/agent/choiceStore";
import type { AgentRun } from "@/lib/agent/types";
import { api } from "@/lib/api";
import type { Speaker } from "@/lib/bible/types";

// AI runs of mode `speaker-tag` (roadmap 0041.8f), `api/maintainer/speakers/ai/runs`, Admin/Maintainer only.
// Mirrors `SpeakerRunContracts.cs`; nulls are omitted by the API. Cancel and resume are the agent-run routes.

const BASE = "/maintainer/speakers/ai/runs";

export const SPEAKER_RUN_MODE = "speaker-tag";

/** Profile and model of the speaker run dialog, remembered in this browser. */
export const speakerAiAgentChoice = createAgentChoiceStore("uw.speakerAi.agent");

export const SPEAKER_RUN_SELECTIONS = ["calibration", "gaps", "uncertain", "range"] as const;
export type SpeakerRunSelection = (typeof SPEAKER_RUN_SELECTIONS)[number];

export interface SpeakerRunRequest {
  selection: SpeakerRunSelection;
  bibleBookId?: number;
  fromChapter?: number;
  fromVerse?: number;
  toChapter?: number;
  toVerse?: number;
  limit?: number;
  askAgain?: boolean;
  profile: string;
  model?: string;
}

export interface StartSpeakerRunRequest extends SpeakerRunRequest {
  withoutCalibration?: boolean;
}

export interface SpeakerCalibrationDifference {
  /** `wrong`, `unknown` or `border`. */
  kind: string;
  bibleBookId: number;
  chapter: number;
  verse: number;
  from: number;
  to: number;
  words: string;
  expected?: number;
  /** `speaker`, `narrator`, `unknown` or `invalid`. */
  answer: string;
  answered?: number;
  confidence?: string;
  reason?: string;
}

export interface SpeakerCalibration {
  runId: number;
  model: string;
  promptVersion: string;
  finishedAt?: string;
  verses: number;
  words: number;
  matching: number;
  wrong: number;
  unknown: number;
  border: number;
  speeches: number;
  speechesRight: number;
  agreement: number;
  unknownShare: number;
  passed: boolean;
  differences?: SpeakerCalibrationDifference[];
}

export interface SpeakerRunEstimate {
  profile: string;
  model: string;
  promptVersion: string;
  passages: number;
  verses: number;
  words: number;
  requests: number;
  estimatedInputTokens: number;
  estimatedCachedInputTokens: number;
  estimatedOutputTokens: number;
  /** Absent when the model has no price. */
  estimatedCostUsd?: number;
  maxTokens?: number;
  maxCostUsd?: number;
  exceedsCap: boolean;
  calibration?: SpeakerCalibration;
  calibrationNeeded: boolean;
  warnings: string[];
}

export interface SpeakerRunReportItem {
  /** `unknown`, `invalid` or `failed`. */
  kind: string;
  id?: number;
  bibleBookId: number;
  chapter: number;
  verse: number;
  toVerse?: number;
  name?: string;
  suggestedSpeakerId?: number;
  confidence?: string;
  reason?: string;
}

export interface SpeakerRunReport {
  runId: number;
  selection: string;
  bibleBookId?: number;
  passages: number;
  answered: number;
  failed: number;
  words: number;
  proposed: number;
  unknown: number;
  invalid: number;
  same: number;
  overtaken: number;
  review: {
    pending: number;
    accepted: number;
    changed: number;
    rejected: number;
    superseded: number;
  };
  calibration?: SpeakerCalibration;
  items: SpeakerRunReportItem[];
  speakers: Speaker[];
}

/** All keys start with `["speakers", "ai"]`, so an invalidation of `["speakers"]` covers them. */
export const speakerAiKeys = {
  all: ["speakers", "ai"] as const,
  estimate: (request: SpeakerRunRequest | null) => ["speakers", "ai", "estimate", request] as const,
  report: (runId: number) => ["speakers", "ai", "runs", runId, "report"] as const,
};

export const speakerAiApi = {
  estimateRun: (body: SpeakerRunRequest, signal?: AbortSignal) =>
    api.post<SpeakerRunEstimate>(`${BASE}/estimate`, body, signal),
  startRun: (body: StartSpeakerRunRequest) => api.post<AgentRun>(BASE, body),
  runReport: (runId: number, signal?: AbortSignal) =>
    api.get<SpeakerRunReport>(`${BASE}/${runId}/report`, signal),
};

/** Estimate of one request (no model call, nothing stored); never reused once the dialog dropped it. */
export const speakerEstimateQuery = (request: SpeakerRunRequest | null) =>
  queryOptions({
    queryKey: speakerAiKeys.estimate(request),
    queryFn: ({ signal }) => speakerAiApi.estimateRun(request as SpeakerRunRequest, signal),
    retry: false,
    staleTime: 0,
    gcTime: 0,
    refetchOnWindowFocus: false,
  });
