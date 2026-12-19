import { api } from "@/lib/api";
import type { GetStrongsOccurrencesResponse } from "@/lib/bible/types";
import type {
  GrammarLanguageFilter,
  GrammarLemmaHit,
  GrammarLemmaResponse,
  GrammarLemmaRowsResponse,
} from "./types";

const lemmaPath = (lemmaKey: string) => `/grammar/lemmas/${encodeURIComponent(lemmaKey)}`;

export const grammarApi = {
  search: async (q: string, language: GrammarLanguageFilter, signal?: AbortSignal) => {
    const params = new URLSearchParams({ q, take: "12" });
    if (language !== "all") params.set("language", language);
    const result = await api.get<{ hits: GrammarLemmaHit[] }>(`/grammar/lemmas?${params}`, signal);
    return result.hits;
  },
  lemma: (lemmaKey: string, signal?: AbortSignal) =>
    api.get<GrammarLemmaResponse>(lemmaPath(lemmaKey), signal),
  /** Verse hits of one form (roadmap 0037.4), 30 per page; NT only so far. */
  occurrences: (
    lemmaKey: string,
    code: string,
    formKey: string,
    page: number,
    signal?: AbortSignal,
  ) => {
    const params = new URLSearchParams({ code, formKey, page: String(page) });
    return api.get<GetStrongsOccurrencesResponse>(
      `${lemmaPath(lemmaKey)}/occurrences?${params}`,
      signal,
    );
  },
  rows: (lemmaKey: string, signal?: AbortSignal) =>
    api.get<GrammarLemmaRowsResponse>(`${lemmaPath(lemmaKey)}/rows`, signal),
};
