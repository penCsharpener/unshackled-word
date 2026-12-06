import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { CompositionKind, CompositionState } from "@/lib/bible/types";

// Review and edit of word composition (roadmap 0034.13): `api/maintainer/composition/entries` and
// `.../proposals`, Admin/Maintainer only. Mirrors `CompositionReviewContracts.cs`; nulls are omitted by the API.

const BASE = "/maintainer/composition";

export type CompositionOutcome = "links" | "primitive" | "foreign" | "unknown";
export type CompositionSource = "text-parse" | "vocab" | "ai" | "human";
export type CompositionLanguage = "greek" | "hebrew" | "aramaic";

/** A part as the maintainer sends it (same shape as the AI answer); the position is the order in the list. */
export interface CompositionPartInput {
  kind: CompositionKind;
  /** Strong's key of the component (`G1909`); omitted when only a form is known. */
  key?: string;
  /** A Greek prefix form from the closed table (`ἀ-`) or Hebrew root letters. */
  form?: string;
  hedged: boolean;
}

/** A stored part with the component's lexicon entry, when the key is in the lexicon. */
export interface CompositionPartDto {
  position: number;
  kind: CompositionKind;
  key?: string;
  form?: string;
  hedged: boolean;
  lemma?: string;
  transliteration?: string;
  gloss?: string;
}

/** One set of an entry: check row and parts (`parts` is empty unless the outcome is `links`). */
export interface CompositionSet {
  status: "confirmed" | "proposed";
  outcome: CompositionOutcome;
  source: CompositionSource;
  /** AI reason or maintainer note. */
  note?: string;
  /** Always `high` on a proposal; omitted on a confirmed set. */
  confidence?: string;
  agentRunId?: number;
  userId?: number;
  updatedAt: string;
  parts: CompositionPartDto[];
}

/** An entry for the editor and the review: lexicon data, public state and both sets. */
export interface CompositionEntry {
  key: string;
  lemma?: string;
  transliteration?: string;
  gloss?: string;
  /** Absent when the key is not in the lexicon. */
  language?: CompositionLanguage;
  state: CompositionState;
  confirmed?: CompositionSet;
  proposed?: CompositionSet;
}

/** `GET .../entries/{strongs}/lexicon`: the English lexicon texts of an entry for the review dialog. */
export interface CompositionLexiconText {
  key: string;
  /** STEP lexicon text without markup, shortened. */
  definition?: string;
  definitionTruncated?: boolean;
  /** Strong's dictionary (Open Scriptures) of the base number. */
  derivation?: string;
  strongsDef?: string;
  kjvDef?: string;
}

/** Body of `PUT .../entries/{strongs}`: a `human` set, confirmed at once; it discards an open proposal of the key. */
export interface SaveCompositionBody {
  outcome: CompositionOutcome;
  parts: CompositionPartInput[];
  note?: string;
}

export interface CompositionProposalsQuery {
  lang?: CompositionLanguage;
  runId?: number;
  /** Only `high` is accepted. */
  confidence?: "high";
  page: number;
  pageSize?: number;
}

export interface CompositionProposalsPage {
  total: number;
  page: number;
  pageSize: number;
  entries: CompositionEntry[];
}

export interface CompositionReviewSkip {
  key: string;
  reason: string;
}

/** Result of a confirm or reject; `entries` holds the new state of each done entry of a key list (empty for a run bulk). */
export interface CompositionReviewResult {
  done: string[];
  skipped: CompositionReviewSkip[];
  entries: CompositionEntry[];
}

/** Confirm body: `keys`, or the run bulk `runId` + `confidence: "high"`; `replaceHuman` only with exactly one key. */
export interface ConfirmCompositionBody {
  keys?: string[];
  runId?: number;
  confidence?: "high";
  replaceHuman?: boolean;
}

export const compositionReviewKeys = {
  all: ["maintainer", "composition", "review"] as const,
  entry: (strongs: string) => ["maintainer", "composition", "review", "entry", strongs] as const,
  lexicon: (strongs: string) =>
    ["maintainer", "composition", "review", "lexicon", strongs] as const,
  proposalsAll: ["maintainer", "composition", "review", "proposals"] as const,
  proposals: (query: CompositionProposalsQuery) =>
    ["maintainer", "composition", "review", "proposals", query] as const,
};

export const compositionReviewApi = {
  /** `GET .../entries/{strongs}`: 404 when the key is not in the lexicon. */
  entry: (strongs: string, signal?: AbortSignal) =>
    api.get<CompositionEntry>(`${BASE}/entries/${encodeURIComponent(strongs)}`, signal),
  /** `GET .../entries/{strongs}/lexicon`: 404 when the entry has neither a STEP nor a dictionary text. */
  lexicon: (strongs: string, signal?: AbortSignal) =>
    api.get<CompositionLexiconText>(
      `${BASE}/entries/${encodeURIComponent(strongs)}/lexicon`,
      signal,
    ),
  /** `PUT .../entries/{strongs}`: 400 with the reason (validator rules, cycle). */
  save: (strongs: string, body: SaveCompositionBody) =>
    api.put<CompositionEntry>(`${BASE}/entries/${encodeURIComponent(strongs)}`, body),
  proposals: (query: CompositionProposalsQuery, signal?: AbortSignal) => {
    const params = new URLSearchParams({ page: String(query.page) });
    if (query.lang) params.set("lang", query.lang);
    if (query.runId !== undefined) params.set("runId", String(query.runId));
    if (query.confidence) params.set("confidence", query.confidence);
    if (query.pageSize !== undefined) params.set("pageSize", String(query.pageSize));
    return api.get<CompositionProposalsPage>(`${BASE}/proposals?${params}`, signal);
  },
  /** One key that cannot be confirmed answers 404/409 (human set, see `replaceHuman`)/400 (cycle). */
  confirm: (body: ConfirmCompositionBody) =>
    api.post<CompositionReviewResult>(`${BASE}/proposals/confirm`, body),
  reject: (keys: string[]) =>
    api.post<CompositionReviewResult>(`${BASE}/proposals/reject`, { keys }),
};

/** Composition entry of one key for the Strong's page editor; only fetched for maintainers. */
export function useCompositionEntry(strongs: string, enabled: boolean) {
  return useQuery({
    queryKey: compositionReviewKeys.entry(strongs),
    queryFn: ({ signal }) => compositionReviewApi.entry(strongs, signal),
    enabled,
    retry: false,
  });
}

/** Lexicon texts of one key for the review dialog; they do not change while the page is open. */
export function useCompositionLexicon(strongs: string) {
  return useQuery({
    queryKey: compositionReviewKeys.lexicon(strongs),
    queryFn: ({ signal }) => compositionReviewApi.lexicon(strongs, signal),
    staleTime: Number.POSITIVE_INFINITY,
    retry: false,
  });
}

/** One page of open proposals; the previous page stays visible while the next one loads. */
export function useCompositionProposals(query: CompositionProposalsQuery) {
  return useQuery({
    queryKey: compositionReviewKeys.proposals(query),
    queryFn: ({ signal }) => compositionReviewApi.proposals(query, signal),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
}
