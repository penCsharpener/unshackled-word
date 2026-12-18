import { useQuery } from "@tanstack/react-query";
import { grammarApi } from "./api";
import type { GrammarLanguageFilter } from "./types";

const STALE_MS = 5 * 60 * 1000;

export const grammarKeys = {
  search: (q: string, language: GrammarLanguageFilter) =>
    ["grammar", "search", q, language] as const,
  lemma: (lemmaKey: string) => ["grammar", "lemma", lemmaKey] as const,
  rows: (lemmaKey: string) => ["grammar", "rows", lemmaKey] as const,
};

export function useGrammarSearch(q: string, language: GrammarLanguageFilter) {
  return useQuery({
    queryKey: grammarKeys.search(q, language),
    queryFn: ({ signal }) => grammarApi.search(q, language, signal),
    staleTime: STALE_MS,
    enabled: q.length > 0,
  });
}

export function useGrammarLemma(lemmaKey: string) {
  return useQuery({
    queryKey: grammarKeys.lemma(lemmaKey),
    queryFn: ({ signal }) => grammarApi.lemma(lemmaKey, signal),
    staleTime: STALE_MS,
    retry: false,
  });
}

export function useGrammarRows(lemmaKey: string) {
  return useQuery({
    queryKey: grammarKeys.rows(lemmaKey),
    queryFn: ({ signal }) => grammarApi.rows(lemmaKey, signal),
    staleTime: STALE_MS,
    retry: false,
  });
}
