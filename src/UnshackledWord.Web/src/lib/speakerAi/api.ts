import { queryOptions } from "@tanstack/react-query";
import { createAgentChoiceStore } from "@/lib/agent/choiceStore";
import type { AgentRun } from "@/lib/agent/types";
import { api } from "@/lib/api";
import type { Speaker, SpeakerProposalPreview, SpeakerProposalWord } from "@/lib/bible/types";

// AI runs of mode `speaker-tag` and the review of their answers (roadmaps 0041.8f/g), `api/maintainer/speakers/ai`,
// Admin/Maintainer only.
// Mirrors `SpeakerRunContracts.cs`; nulls are omitted by the API. Cancel and resume are the agent-run routes.

const BASE = "/maintainer/speakers/ai/runs";
const PROPOSALS = "/maintainer/speakers/ai/proposals";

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

export const SPEAKER_REVIEW_STATES = ["pending", "decided", "unknown"] as const;
export type SpeakerReviewState = (typeof SPEAKER_REVIEW_STATES)[number];
export const SPEAKER_CONFIDENCES = ["high", "low"] as const;

export interface SpeakerProposalFilter {
  state: SpeakerReviewState;
  bibleBookId?: number;
  runId?: number;
  /** `high` or `low`. */
  confidence?: string;
  page: number;
}

/** One answered speech of a run. */
export interface SpeakerRunProposal {
  id: number;
  runId?: number;
  model?: string;
  bibleBookId: number;
  chapter: number;
  kind: "speaker" | "narrator" | "unknown" | "invalid";
  speakerId?: number;
  name?: string;
  suggestedSpeakerId?: number;
  confidence?: "high" | "low";
  reason?: string;
  /** Absent for `unknown` and `invalid`. */
  state?: "pending" | "accepted" | "changed" | "rejected" | "superseded";
  /** State `changed`; absent = narrator. */
  finalSpeakerId?: number;
  stale: boolean;
  words: SpeakerProposalWord[];
  createdAt: string;
  decidedAt?: string;
  decidedByDisplayName?: string;
}

export interface SpeakerRunProposalList {
  proposals: SpeakerRunProposal[];
  speakers: Speaker[];
  total: number;
  /** All pending items, whatever the filters. */
  pending: number;
  page: number;
  pageSize: number;
}

export type SpeakerDecision =
  | { ids: number[]; action: "accept" | "reject" }
  | ({ ids: [number]; action: "change" } & ({ speakerId: number } | { narrator: true }));

export interface SpeakerDecisionResult {
  id: number;
  status: "ok" | "stale" | "notPending" | "notFound";
}

export interface SpeakerDecisionResponse {
  results: SpeakerDecisionResult[];
  pending: number;
}

export const SPEAKER_PROPOSAL_PAGE_SIZE = 20;

/** All keys start with `["speakers", "ai"]`, so an invalidation of `["speakers"]` covers them. */
export const speakerAiKeys = {
  all: ["speakers", "ai"] as const,
  estimate: (request: SpeakerRunRequest | null) => ["speakers", "ai", "estimate", request] as const,
  report: (runId: number) => ["speakers", "ai", "runs", runId, "report"] as const,
  proposals: ["speakers", "ai", "proposals"] as const,
  proposalPage: (filter: SpeakerProposalFilter) => ["speakers", "ai", "proposals", filter] as const,
};

export const speakerAiApi = {
  estimateRun: (body: SpeakerRunRequest, signal?: AbortSignal) =>
    api.post<SpeakerRunEstimate>(`${BASE}/estimate`, body, signal),
  startRun: (body: StartSpeakerRunRequest) => api.post<AgentRun>(BASE, body),
  runReport: (runId: number, signal?: AbortSignal) =>
    api.get<SpeakerRunReport>(`${BASE}/${runId}/report`, signal),
  proposals: (filter: SpeakerProposalFilter, signal?: AbortSignal) => {
    const query = new URLSearchParams({
      state: filter.state,
      page: String(filter.page),
      pageSize: String(SPEAKER_PROPOSAL_PAGE_SIZE),
    });
    if (filter.bibleBookId) query.set("bibleBookId", String(filter.bibleBookId));
    if (filter.runId) query.set("runId", String(filter.runId));
    if (filter.confidence) query.set("confidence", filter.confidence);
    return api.get<SpeakerRunProposalList>(`${PROPOSALS}?${query}`, signal);
  },
  previewProposal: (id: number, level: number, signal?: AbortSignal) =>
    api.get<SpeakerProposalPreview>(`${PROPOSALS}/${id}/preview?level=${level}`, signal),
  decide: (body: SpeakerDecision) => api.post<SpeakerDecisionResponse>(`${PROPOSALS}/decide`, body),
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
