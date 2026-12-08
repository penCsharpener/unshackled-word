import type { AgentRunEstimate, AgentRunRangeRequest } from "@/lib/agent/types";
import { ApiError } from "@/lib/api";

/** Estimate of one block: `nothing` when the server found no unit left to tag (404), not an error. */
export type BlockEstimate =
  | { kind: "ok"; estimate: AgentRunEstimate }
  | { kind: "nothing" }
  | { kind: "error"; error: unknown };

/**
 * Estimates every block, at most `concurrency` requests at a time (a whole-book estimate builds every package on the server).
 * The answers keep the order of `requests`. An abort stops the remaining requests and rejects.
 */
export async function estimateBlocks(
  requests: readonly AgentRunRangeRequest[],
  estimate: (request: AgentRunRangeRequest, signal?: AbortSignal) => Promise<AgentRunEstimate>,
  concurrency = 3,
  signal?: AbortSignal,
): Promise<BlockEstimate[]> {
  const results: BlockEstimate[] = new Array(requests.length);
  let next = 0;
  async function worker() {
    while (next < requests.length) {
      signal?.throwIfAborted();
      const index = next++;
      const request = requests[index] as AgentRunRangeRequest;
      try {
        results[index] = { kind: "ok", estimate: await estimate(request, signal) };
      } catch (error) {
        if (signal?.aborted) throw error;
        results[index] =
          error instanceof ApiError && error.status === 404
            ? { kind: "nothing" }
            : { kind: "error", error };
      }
    }
  }
  await Promise.all(
    Array.from({ length: Math.max(1, Math.min(concurrency, requests.length)) }, worker),
  );
  return results;
}
