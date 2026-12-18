import { api } from "@/lib/api";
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
  rows: (lemmaKey: string, signal?: AbortSignal) =>
    api.get<GrammarLemmaRowsResponse>(`${lemmaPath(lemmaKey)}/rows`, signal),
};
