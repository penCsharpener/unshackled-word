import { createAgentChoiceStore, useAgentChoiceOf } from "@/lib/agent/choiceStore";
import type { AgentRun } from "@/lib/agent/types";
import { api } from "@/lib/api";
import type { GrammarAddition } from "@/lib/grammar/types";

// Proposed forms of the Grammatik paradigms (roadmap 0037.11f): runs under `api/maintainer/grammar-forms/additions/runs`,
// review list and actions under `…/additions/review`, Admin/Maintainer only. Mirrors `FormFillContracts.cs` and
// `GrammarFormsContracts.cs`; nulls are omitted by the API.

const BASE = "/maintainer/grammar-forms/additions";

/** Profile and model of the form-fill run card, remembered in this browser. */
export const formFillAgentChoice = createAgentChoiceStore("uw.formFill.agent");

export function useFormFillAgentChoice() {
  return useAgentChoiceOf(formFillAgentChoice);
}

export type FormFillLanguage = "grc" | "hbo" | "arc";

export interface FormFillRunRequest {
  language: FormFillLanguage;
  partOfSpeech?: string;
  /** Table id (`finite.indicative.active`) or prefix ending in `.*` (`participle.*`); absent = every table. */
  tableFilter?: string;
  /** Lemma groups of the run, 1..500 (API default 20). */
  limit?: number;
  includeRejected?: boolean;
  profile: string;
  model?: string;
}

export interface FormFillRunEstimate {
  profile: string;
  model: string;
  promptVersion: string;
  groups: number;
  slots: number;
  estimatedInputTokens: number;
  estimatedOutputTokens: number;
  estimatedCostUsd: number;
  warnings: string[];
}

export interface FormFillRunReport {
  runId: number;
  tableFilter?: string;
  proposed: number;
  nulls: number;
  rejected: number;
  extras: number;
  /** Review outcome so far: confirmed unchanged, edited by a maintainer, rejected. */
  reviewConfirmed: number;
  reviewEdited: number;
  reviewRejected: number;
  proposals: {
    additionId: number;
    lemmaKey: string;
    code: string;
    form: string;
    status: string;
    origin: string;
  }[];
  items: {
    lemmaKey: string;
    code: string;
    /** `null` (no such form), `rejected` (validator) or `extra` (code not asked). */
    kind: string;
    form?: string;
    reason?: string;
  }[];
}

export type FormFillStatus = "proposed" | "confirmed" | "rejected";
export type FormFillStatusFilter = FormFillStatus | "all";

/** An attested form of the same table, for comparison. */
export interface FormFillNeighbour {
  code: string;
  label: string;
  form: string;
}

/** One row of the review list. */
export interface FormFillRow {
  addition: GrammarAddition;
  lemma: string;
  /** Decoded German label of the slot; empty when the group is gone. */
  label: string;
  /** Occurrences of attested rows of the same form; above 0 the proposal can only be rejected. */
  attested: number;
  /** Paradigm table id of the slot; empty without a layout cell. */
  table?: string;
  neighbours?: FormFillNeighbour[];
}

export interface FormFillList {
  page: number;
  pageSize: number;
  total: number;
  proposed: number;
  confirmed: number;
  rejected: number;
  rows: FormFillRow[];
}

export type FormFillAction = "confirm" | "edit" | "reject";

/** Stable identity of a review row. */
export const formFillRowKey = (row: FormFillRow): string => String(row.addition.id);

export const formFillApi = {
  estimateRun: (body: FormFillRunRequest, signal?: AbortSignal) =>
    api.post<FormFillRunEstimate>(`${BASE}/runs/estimate`, body, signal),
  startRun: (body: FormFillRunRequest) => api.post<AgentRun>(`${BASE}/runs`, body),
  runReport: (runId: number, signal?: AbortSignal) =>
    api.get<FormFillRunReport>(`${BASE}/runs/${runId}/report`, signal),
  list: (
    params: { lemma: string; table: string; status: FormFillStatusFilter; page: number },
    signal?: AbortSignal,
  ) => {
    const query = new URLSearchParams({ status: params.status, page: String(params.page) });
    if (params.lemma.trim() !== "") query.set("lemma", params.lemma.trim());
    if (params.table.trim() !== "") query.set("tableFilter", params.table.trim());
    return api.get<FormFillList>(`${BASE}/review?${query}`, signal);
  },
  review: (row: FormFillRow, action: FormFillAction, form?: string) =>
    api.put<{ addition: GrammarAddition }>(`${BASE}/review`, {
      id: row.addition.id,
      action,
      ...(form === undefined ? {} : { form }),
    }),
};
