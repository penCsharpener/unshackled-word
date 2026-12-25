import { useQuery } from "@tanstack/react-query";
import { ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { retryUnlessRateLimited } from "@/lib/queryClient";
import { printLayoutApi, printLayoutKeys } from "./api";

/** The editions the caller may see; waits for the session, so the answer is the signed-in one. */
export function usePrintLayouts(wanted = true) {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: printLayoutKeys.list(user?.userId ?? null),
    queryFn: ({ signal }) => printLayoutApi.list(signal),
    enabled: wanted && status !== "loading",
  });
}

/** A missing edition stays missing: do not ask twice. */
const retryUnlessMissing = (count: number, error: Error) =>
  !(error instanceof ApiError && error.status === 404) && retryUnlessRateLimited(count, error);

/** The column starts of an edition; `id` undefined loads nothing. */
export function usePrintColumns(id: number | undefined) {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: printLayoutKeys.columns(id ?? 0, user?.userId ?? null),
    queryFn: ({ signal }) => printLayoutApi.columns(id as number, signal),
    enabled: status !== "loading" && id !== undefined,
    staleTime: 5 * 60_000,
    retry: retryUnlessMissing,
  });
}

/** One edition; `id` undefined (a broken address) loads nothing. */
export function usePrintLayout(id: number | undefined) {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: printLayoutKeys.detail(id ?? 0, user?.userId ?? null),
    queryFn: ({ signal }) => printLayoutApi.get(id as number, signal),
    enabled: status !== "loading" && id !== undefined,
    retry: retryUnlessMissing,
  });
}
