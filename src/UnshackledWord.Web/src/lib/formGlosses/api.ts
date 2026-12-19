import { createAgentChoiceStore, useAgentChoiceOf } from "@/lib/agent/choiceStore";
import type { AgentRun } from "@/lib/agent/types";
import { api } from "@/lib/api";

// German glosses of the Grammatik forms (roadmap 0037.7): `api/maintainer/grammar-forms/glosses*`, Admin/Maintainer only.
// Mirrors `FormGlossContracts.cs`; nulls are omitted by the API.

const BASE = "/maintainer/grammar-forms/glosses";

/** Profile and model of the form-gloss run card, remembered in this browser. */
export const formGlossAgentChoice = createAgentChoiceStore("uw.formGloss.agent");

export function useFormGlossAgentChoice() {
  return useAgentChoiceOf(formGlossAgentChoice);
}

export type FormGlossLanguage = "grc" | "hbo" | "arc";

/** Part of speech groups a run can select, in the order of the select. */
export const FORM_GLOSS_PARTS_OF_SPEECH = [
  "verb",
  "noun",
  "nounProper",
  "adjective",
  "adverb",
  "pronoun",
  "preposition",
  "conjunction",
  "particle",
  "interjection",
  "article",
] as const;

export interface FormGlossRunRequest {
  language: FormGlossLanguage;
  partOfSpeech?: string;
  /** Lemma groups of the run, 1..500 (API default 20). */
  limit?: number;
  includeRejected?: boolean;
  profile: string;
  model?: string;
}

export interface FormGlossRunEstimate {
  profile: string;
  model: string;
  promptVersion: string;
  groups: number;
  codes: number;
  estimatedInputTokens: number;
  estimatedOutputTokens: number;
  estimatedCostUsd: number;
  warnings: string[];
}

export interface FormGlossRunReport {
  runId: number;
  proposed: number;
  rejected: number;
  proposals: { lemmaKey: string; code: string; suffix: string; gloss: string }[];
  items: { lemmaKey: string; code: string; suffix: string; reason: string }[];
}

export type FormGlossStatus = "proposed" | "confirmed" | "rejected";
export type FormGlossStatusFilter = FormGlossStatus | "all";

/** One row of the review list. */
export interface FormGlossRow {
  lemmaKey: string;
  lemma: string;
  code: string;
  /** Hebrew suffix, empty for Greek. */
  suffix: string;
  /** Decoded German label of the code; empty when the group is gone. */
  label: string;
  example: string;
  gloss: string;
  status: FormGlossStatus;
  source: "ai" | "human";
  updatedAt: string;
}

export interface FormGlossList {
  page: number;
  pageSize: number;
  total: number;
  proposed: number;
  confirmed: number;
  rejected: number;
  rows: FormGlossRow[];
}

export type FormGlossAction = "confirm" | "edit" | "reject";

export interface FormGlossReviewResult {
  gloss: string;
  status: FormGlossStatus;
  source: "ai" | "human";
  updatedAt: string;
}

/** Stable identity of a gloss row. */
export function glossRowKey(row: Pick<FormGlossRow, "lemmaKey" | "code" | "suffix">): string {
  return `${row.lemmaKey}|${row.code}|${row.suffix}`;
}

export const formGlossApi = {
  estimateRun: (body: FormGlossRunRequest, signal?: AbortSignal) =>
    api.post<FormGlossRunEstimate>(`${BASE}/runs/estimate`, body, signal),
  startRun: (body: FormGlossRunRequest) => api.post<AgentRun>(`${BASE}/runs`, body),
  runReport: (runId: number, signal?: AbortSignal) =>
    api.get<FormGlossRunReport>(`${BASE}/runs/${runId}/report`, signal),
  list: (
    params: { lemma: string; status: FormGlossStatusFilter; page: number },
    signal?: AbortSignal,
  ) => {
    const query = new URLSearchParams({ status: params.status, page: String(params.page) });
    if (params.lemma.trim() !== "") query.set("lemma", params.lemma.trim());
    return api.get<FormGlossList>(`${BASE}?${query}`, signal);
  },
  review: (
    row: Pick<FormGlossRow, "lemmaKey" | "code" | "suffix">,
    action: FormGlossAction,
    gloss?: string,
  ) =>
    api.put<FormGlossReviewResult>(BASE, {
      lemmaKey: row.lemmaKey,
      code: row.code,
      suffix: row.suffix,
      action,
      ...(gloss === undefined ? {} : { gloss }),
    }),
};
