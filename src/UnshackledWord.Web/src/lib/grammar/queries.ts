import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { grammarApi } from "./api";
import type { GrammarLanguageFilter } from "./types";

/** Short: a maintainer corrects LXX tags in the review and comes back to the page, which then refetches on focus. */
const STALE_MS = 30 * 1000;

export const grammarKeys = {
  search: (q: string, language: GrammarLanguageFilter) =>
    ["grammar", "search", q, language] as const,
  lemma: (lemmaKey: string) => ["grammar", "lemma", lemmaKey] as const,
  occurrences: (
    lemmaKey: string,
    code: string,
    formKey: string,
    suffix: string,
    corpus: string,
    status: string,
    page: number,
  ) => ["grammar", "occurrences", lemmaKey, code, formKey, suffix, corpus, status, page] as const,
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

/** One page of the verses where a form occurs (the verse panel); `code` and `formKey` undefined = panel closed. */
export function useGrammarOccurrences(
  lemmaKey: string,
  form: { code: string; formKey: string; suffix?: string; corpus?: string; status?: string } | null,
  page: number,
) {
  return useQuery({
    queryKey: grammarKeys.occurrences(
      lemmaKey,
      form?.code ?? "",
      form?.formKey ?? "",
      form?.suffix ?? "",
      form?.corpus ?? "",
      form?.status ?? "",
      page,
    ),
    queryFn: ({ signal }) =>
      grammarApi.occurrences(lemmaKey, form?.code ?? "", form?.formKey ?? "", page, signal, {
        corpus: form?.corpus,
        suffix: form?.suffix,
        status: form?.status,
      }),
    staleTime: STALE_MS,
    placeholderData: keepPreviousData,
    retry: false,
    enabled: form !== null,
  });
}
