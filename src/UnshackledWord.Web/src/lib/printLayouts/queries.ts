import { useQuery } from "@tanstack/react-query";
import { ApiError } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { retryUnlessRateLimited } from "@/lib/queryClient";
import { printLayoutApi, printLayoutKeys } from "./api";

/** The editions the caller may see; waits for the session, so the answer is the signed-in one. */
export function usePrintLayouts() {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: printLayoutKeys.list(user?.userId ?? null),
    queryFn: ({ signal }) => printLayoutApi.list(signal),
    enabled: status !== "loading",
  });
}

/** One edition; `id` undefined (a broken address) loads nothing. */
export function usePrintLayout(id: number | undefined) {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: printLayoutKeys.detail(id ?? 0, user?.userId ?? null),
    queryFn: ({ signal }) => printLayoutApi.get(id as number, signal),
    enabled: status !== "loading" && id !== undefined,
    // a missing edition stays missing: do not ask twice
    retry: (count, error) =>
      !(error instanceof ApiError && error.status === 404) && retryUnlessRateLimited(count, error),
  });
}
