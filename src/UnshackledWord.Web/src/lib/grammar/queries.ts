import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { grammarApi } from "./api";
import type {
  GrammarAdditionBody,
  GrammarAdditionResult,
  GrammarAdditionReviewBody,
  GrammarLanguageFilter,
} from "./types";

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
  byStrongs: (strongs: string) => ["grammar", "byStrongs", strongs] as const,
  additions: (lemmaKey: string) => ["grammar", "additions", lemmaKey] as const,
};

export function useGrammarSearch(q: string, language: GrammarLanguageFilter) {
  return useQuery({
    queryKey: grammarKeys.search(q, language),
    queryFn: ({ signal }) => grammarApi.search(q, language, signal),
    staleTime: STALE_MS,
    enabled: q.length > 0,
  });
}

/** The lemma keys of the paradigm groups of a Strong's number: "Alle Formen" shows only when there is one (roadmap 0037.8f). */
export function useGrammarLemmaKeys(strongs: string | null | undefined) {
  return useQuery({
    queryKey: grammarKeys.byStrongs(strongs ?? ""),
    queryFn: ({ signal }) => grammarApi.lemmaKeysByStrongs(strongs ?? "", signal),
    staleTime: 5 * 60 * 1000,
    retry: false,
    enabled: Boolean(strongs),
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

/** Maintainer: the added forms of the group (id and source for editing and removing); only fetched when `enabled`. */
export function useGrammarAdditions(lemmaKey: string, enabled: boolean) {
  return useQuery({
    queryKey: grammarKeys.additions(lemmaKey),
    queryFn: ({ signal }) => grammarApi.additions(lemmaKey, signal),
    staleTime: STALE_MS,
    retry: false,
    enabled,
  });
}

/** Add, change or remove an added form; the answer carries the updated group, which replaces the cached page data. */
export function useSaveGrammarAddition(lemmaKey: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: { id?: number; body: GrammarAdditionBody }) =>
      request.id === undefined
        ? grammarApi.addAddition(request.body)
        : grammarApi.updateAddition(request.id, request.body),
    onSuccess: (result) => refreshAfter(queryClient, lemmaKey, result),
  });
}

/** Maintainer: confirm, edit (saved confirmed) or reject a proposed added form. */
export function useReviewGrammarAddition(lemmaKey: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body: GrammarAdditionReviewBody) => grammarApi.reviewAddition(body),
    onSuccess: (result) => refreshAfter(queryClient, lemmaKey, result),
  });
}

export function useRemoveGrammarAddition(lemmaKey: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: number) => grammarApi.removeAddition(id),
    onSuccess: (result) => refreshAfter(queryClient, lemmaKey, result),
  });
}

function refreshAfter(
  queryClient: ReturnType<typeof useQueryClient>,
  lemmaKey: string,
  result: GrammarAdditionResult,
) {
  if (result.lemma) queryClient.setQueryData(grammarKeys.lemma(lemmaKey), result.lemma);
  return Promise.all([
    queryClient.invalidateQueries({ queryKey: grammarKeys.additions(lemmaKey) }),
    queryClient.invalidateQueries({ queryKey: grammarKeys.rows(lemmaKey) }),
  ]);
}
