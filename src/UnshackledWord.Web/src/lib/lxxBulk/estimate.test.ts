import { describe, expect, it, vi } from "vitest";
import type { AgentRunEstimate, AgentRunRangeRequest } from "@/lib/agent/types";
import { ApiError } from "@/lib/api";
import { estimate as estimateFixture } from "@/test/agentFixtures";
import { estimateBlocks } from "./estimate";

const request = (book: number): AgentRunRangeRequest => ({
  book,
  fromChapter: 1,
  fromVerse: 1,
  toChapter: 2,
  profile: "p",
  mode: "lxx-tag",
  skipOpenProposals: true,
});

describe("estimateBlocks", () => {
  it("keeps the order, reports a 404 as nothing to do and other failures as errors, at most n at a time", async () => {
    let running = 0;
    let peak = 0;
    const fn = vi.fn(async (body: AgentRunRangeRequest): Promise<AgentRunEstimate> => {
      running += 1;
      peak = Math.max(peak, running);
      await new Promise((resolve) => setTimeout(resolve, 1));
      running -= 1;
      if (body.book === 2) throw new ApiError(404, "nothing");
      if (body.book === 3) throw new ApiError(400, "bad");
      return { ...estimateFixture, verses: body.book };
    });

    const results = await estimateBlocks([1, 2, 3, 4, 5].map(request), fn, 2);

    expect(results.map((r) => r.kind)).toEqual(["ok", "nothing", "error", "ok", "ok"]);
    expect(results[4]).toMatchObject({ kind: "ok", estimate: { verses: 5 } });
    expect(peak).toBe(2);
    expect(fn).toHaveBeenCalledTimes(5);
  });
});
