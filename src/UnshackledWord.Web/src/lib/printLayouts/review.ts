/**
 * Suggestions for printed editions (roadmap 0040.12f): the author's own list and the maintainers' review. Mirrors
 * `Domain.WebApi/PrintLayouts/PrintProposalContracts.cs`.
 */
import { type QueryClient, useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";
import { printLayoutKeys } from "./api";
import type { PageContent, PrintPageData, PrintProposal } from "./page";
import type { PrintLayout, PrintLayoutProblem } from "./types";

export const REASON_MAX_LENGTH = 500;
/** Every page suggestion shows two previews, so a list page stays short. */
export const REVIEW_PAGE_SIZE = 10;

export interface ReviewPageItem {
  id: number;
  printLayoutId: number;
  printLayoutName: string;
  /** `proposed`: the edition must be accepted first. */
  printLayoutState: PrintLayout["state"];
  page: number;
  current: PrintPageData;
  /** Absent if the suggestion no longer passes the rules (`problem`). */
  proposed?: PrintPageData;
  problem?: PrintLayoutProblem;
  content: PageContent;
  authorUserId: number;
  authorDisplayName: string;
  createdAt: string;
  stale: boolean;
}

export interface ReviewEditionItem {
  printLayout: PrintLayout;
  authorUserId?: number;
  authorDisplayName?: string;
}

export interface ReviewList {
  editions: ReviewEditionItem[];
  pages: ReviewPageItem[];
  total: number;
  page: number;
  pageSize: number;
}

export type Decision = { target: "page" | "edition"; id: number } & (
  | { kind: "accept"; force?: boolean }
  | { kind: "reject"; reason?: string }
);

const REVIEW = "/maintainer/print-layout-proposals";

export const reviewApi = {
  mine: async (signal?: AbortSignal) =>
    (await api.get<{ proposals: PrintProposal[] }>("/printLayouts/proposals/mine", signal))
      .proposals,
  list: (page: number, signal?: AbortSignal) =>
    api.get<ReviewList>(`${REVIEW}?page=${page}&pageSize=${REVIEW_PAGE_SIZE}`, signal),
  decide: (decision: Decision) => {
    const base = decision.target === "edition" ? `${REVIEW}/editions` : REVIEW;
    const body =
      decision.kind === "reject"
        ? { reason: decision.reason }
        : decision.force
          ? { force: true }
          : {};
    return api.post<unknown>(`${base}/${decision.id}/${decision.kind}`, body);
  },
};

export const proposalKeys = {
  mine: (userId: number | null) => ["printLayouts", "proposals", "mine", userId] as const,
  review: (userId: number | null, page: number) =>
    ["printLayouts", "proposals", "review", userId, page] as const,
};

/** The caller's page suggestions, newest first, all states. */
export function useMyPrintProposals(enabled: boolean) {
  const { user } = useAuth();
  return useQuery({
    queryKey: proposalKeys.mine(user?.userId ?? null),
    queryFn: ({ signal }) => reviewApi.mine(signal),
    enabled: enabled && !!user,
  });
}

/** After a write or a decision: column starts, editions, pages and suggestion lists are read again. */
export function refreshPrintViews(queryClient: QueryClient) {
  // removed, not only invalidated: the book view must not paint the old columns first
  queryClient.removeQueries({ queryKey: ["printLayouts", "columns"] });
  return queryClient.invalidateQueries({ queryKey: printLayoutKeys.all });
}
