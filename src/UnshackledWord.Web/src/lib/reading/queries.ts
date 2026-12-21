import { type QueryClient, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/lib/auth/AuthContext";
import { type PassPatch, readingApi } from "./api";

export const readingKeys = {
  /** Prefix of everything about reading progress. */
  all: ["reading"] as const,
  passes: ["reading", "passes"] as const,
  /** Prefix of the overviews of all read-throughs. */
  overviews: ["reading", "overview"] as const,
  overview: (passId: number) => ["reading", "overview", passId] as const,
  chapter: (bookId: number | undefined, chapter: number | undefined, passId?: number) =>
    ["reading", "chapter", bookId, chapter, passId] as const,
};

/** After a tick: counts of the list and the overview are old now. The open chapter keeps its own truth. */
export function invalidateReadingTotals(client: QueryClient) {
  return Promise.all([
    client.invalidateQueries({ queryKey: readingKeys.passes }),
    client.invalidateQueries({ queryKey: readingKeys.overviews }),
  ]);
}

/** Own read-throughs, oldest first; only asked while signed in. */
export function usePasses() {
  const { status } = useAuth();
  return useQuery({
    queryKey: readingKeys.passes,
    queryFn: ({ signal }) => readingApi.passes(signal),
    enabled: status === "authenticated",
    staleTime: 0,
    select: (response) => response.passes,
  });
}

export function usePassOverview(passId: number | undefined) {
  return useQuery({
    queryKey: readingKeys.overview(passId ?? 0),
    queryFn: ({ signal }) => readingApi.overview(passId as number, signal),
    enabled: passId !== undefined,
    staleTime: 0,
  });
}

/** Create, rename, activate, finish and delete; each one refreshes the list, overviews and open chapters everywhere. */
export function useReadingPassActions() {
  const client = useQueryClient();
  const refresh = () => client.invalidateQueries({ queryKey: readingKeys.all });
  const create = useMutation({
    mutationFn: (name: string) => readingApi.createPass(name),
    onSuccess: refresh,
  });
  const update = useMutation({
    mutationFn: ({ id, patch }: { id: number; patch: PassPatch }) =>
      readingApi.updatePass(id, patch),
    onSuccess: refresh,
  });
  const remove = useMutation({
    mutationFn: (id: number) => readingApi.deletePass(id),
    onSuccess: refresh,
  });
  return { create, update, remove };
}
