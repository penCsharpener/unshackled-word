import { api } from "@/lib/api";
import type { GetStrongsOccurrencesResponse } from "@/lib/bible/types";
import type {
  GrammarAddition,
  GrammarAdditionBody,
  GrammarAdditionResult,
  GrammarAdditionReviewBody,
  GrammarLanguageFilter,
  GrammarLemmaHit,
  GrammarLemmaResponse,
  GrammarLemmaRowsResponse,
} from "./types";

const lemmaPath = (lemmaKey: string) => `/grammar/lemmas/${encodeURIComponent(lemmaKey)}`;

const ADDITIONS = "/maintainer/grammar-forms/additions";

export const grammarApi = {
  search: async (q: string, language: GrammarLanguageFilter, signal?: AbortSignal) => {
    const params = new URLSearchParams({ q, take: "12" });
    if (language !== "all") params.set("language", language);
    const result = await api.get<{ hits: GrammarLemmaHit[] }>(`/grammar/lemmas?${params}`, signal);
    return result.hits;
  },
  lemma: (lemmaKey: string, signal?: AbortSignal) =>
    api.get<GrammarLemmaResponse>(lemmaPath(lemmaKey), signal),
  /** Verse hits of one form (roadmap 0037.4), 30 per page. */
  occurrences: (
    lemmaKey: string,
    code: string,
    formKey: string,
    page: number,
    signal?: AbortSignal,
    options: { corpus?: string; suffix?: string; status?: string } = {},
  ) => {
    const params = new URLSearchParams({ code, formKey, page: String(page) });
    if (options.corpus === "ot" || options.corpus === "lxx") params.set("corpus", options.corpus);
    if (options.status === "proposed") params.set("status", "proposed");
    if (options.suffix) params.set("suffix", options.suffix);
    return api.get<GetStrongsOccurrencesResponse>(
      `${lemmaPath(lemmaKey)}/occurrences?${params}`,
      signal,
    );
  },
  /** The lemma keys of the groups of one Strong's number (roadmap 0037.8f); empty when the Grammatik page has none. */
  lemmaKeysByStrongs: async (strongs: string, signal?: AbortSignal) =>
    (
      await api.get<{ lemmaKeys: string[] }>(
        `/grammar/strongs/${encodeURIComponent(strongs)}/lemmas`,
        signal,
      )
    ).lemmaKeys,
  rows: (lemmaKey: string, signal?: AbortSignal) =>
    api.get<GrammarLemmaRowsResponse>(`${lemmaPath(lemmaKey)}/rows`, signal),
  /** Maintainer: the added forms of a group with id and source. */
  additions: async (lemmaKey: string, signal?: AbortSignal) => {
    const result = await api.get<{ additions: GrammarAddition[] }>(
      `${ADDITIONS}?${new URLSearchParams({ lemmaKey })}`,
      signal,
    );
    return result.additions;
  },
  addAddition: (body: GrammarAdditionBody) => api.post<GrammarAdditionResult>(ADDITIONS, body),
  updateAddition: (id: number, body: GrammarAdditionBody) =>
    api.put<GrammarAdditionResult>(`${ADDITIONS}/${id}`, body),
  reviewAddition: (body: GrammarAdditionReviewBody) =>
    api.put<GrammarAdditionResult>(`${ADDITIONS}/review`, body),
  removeAddition: (id: number) => api.delete<GrammarAdditionResult>(`${ADDITIONS}/${id}`),
};
