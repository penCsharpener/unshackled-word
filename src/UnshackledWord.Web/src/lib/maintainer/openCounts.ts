import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { hasWriteRole } from "@/lib/auth/roles";

/** Open items per review queue. */
export interface OpenCounts {
  agent: number;
  lxx: number;
  notes: number;
  speakers: number;
  tsk: number;
  printLayouts: number;
}

/** Open items by the key of the entry in `lib/nav/navItems.ts`. */
export type NavCounts = Readonly<Record<string, number | undefined>>;

const byNavItem = (counts: OpenCounts): NavCounts => ({
  proposals: counts.agent,
  lxxReview: counts.lxx,
  noteReview: counts.notes,
  speakerReview: counts.speakers,
  tskReview: counts.tsk,
  printReview: counts.printLayouts,
});

/** Counts of the review cards, asked again on every mount; never asked without a write role. */
export function useOpenCounts() {
  const { user } = useAuth();
  return useQuery({
    queryKey: ["maintainer", "open-counts", user?.userId],
    queryFn: ({ signal }) => api.get<OpenCounts>("/maintainer/open-counts", signal),
    enabled: hasWriteRole(user),
    staleTime: 0,
    select: byNavItem,
  });
}
