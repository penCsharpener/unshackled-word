import { type QueryClient, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useAuth } from "@/lib/auth/AuthContext";
import { type MarkBookRequest, type PassPatch, readingApi } from "./api";

/** Every key of data carries the user id: after a change of account the next user must not see the cache of the last one. */
export const readingKeys = {
  /** Prefix of everything about reading progress. */
  all: ["reading"] as const,
  /** Prefix of the lists of read-throughs. */
  passes: ["reading", "passes"] as const,
  myPasses: (userId: number | undefined) => ["reading", "passes", userId] as const,
  /** Prefix of the overviews of all read-throughs. */
  overviews: ["reading", "overview"] as const,
  overview: (userId: number | undefined, passId: number) =>
    ["reading", "overview", userId, passId] as const,
  /** Prefix of the read verses of all chapters. */
  chapters: ["reading", "chapter"] as const,
  chapter: (
    userId: number | undefined,
    bookId: number | undefined,
    chapter: number | undefined,
    passId?: number,
  ) => ["reading", "chapter", userId, bookId, chapter, passId] as const,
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
  const { status, user } = useAuth();
  return useQuery({
    queryKey: readingKeys.myPasses(user?.userId),
    queryFn: ({ signal }) => readingApi.passes(signal),
    enabled: status === "authenticated",
    staleTime: 0,
    select: (response) => response.passes,
  });
}

export function usePassOverview(passId: number | undefined) {
  const { user } = useAuth();
  return useQuery({
    queryKey: readingKeys.overview(user?.userId, passId ?? 0),
    queryFn: ({ signal }) => readingApi.overview(passId as number, signal),
    enabled: passId !== undefined,
    staleTime: 0,
  });
}

/** Ticks a whole book or chapter; open verse grids are thrown away so that they load the new state. */
export function useMarkBook() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ bookId, ...body }: MarkBookRequest & { bookId: number }) =>
      readingApi.markBook(bookId, body),
    onSettled: () => {
      client.removeQueries({ queryKey: readingKeys.chapters });
      return invalidateReadingTotals(client);
    },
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
