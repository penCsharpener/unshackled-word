import { describe, expect, it, vi } from "vitest";
import type { AgentRun, StartAgentRunRequest } from "@/lib/agent/types";
import { ApiError } from "@/lib/api";
import { run as runFixture } from "@/test/agentFixtures";
import type { LxxBulkBlock } from "./blocks";
import { type BulkQueueApi, type BulkSettings, blockRequest, createBulkQueue } from "./queue";

const block = (book: number, fromChapter = 1, toChapter = fromChapter): LxxBulkBlock => ({
  book,
  fromChapter,
  toChapter,
  units: 10,
});

const settings: BulkSettings = { profile: "p", redoOpen: false };

/** Runs advance only when the test says so; `get` answers from `states`. */
function fakeApi(options: { refuse?: Record<number, number> } = {}) {
  let nextId = 100;
  const states = new Map<number, AgentRun>();
  const started: StartAgentRunRequest[] = [];
  const cancelled: number[] = [];
  const api: BulkQueueApi = {
    start: vi.fn(async (body: StartAgentRunRequest) => {
      started.push(body);
      const status = options.refuse?.[body.book];
      if (status) throw new ApiError(status, "refused");
      const id = nextId++;
      const run = {
        ...runFixture,
        id,
        book: body.book,
        status: "running",
        packages: 2,
      } as AgentRun;
      states.set(id, run);
      return run;
    }),
    get: vi.fn(async (id: number) => states.get(id) as AgentRun),
    cancel: vi.fn(async (id: number) => {
      cancelled.push(id);
      const run = { ...(states.get(id) as AgentRun), status: "cancelled" as const };
      states.set(id, run);
      return run;
    }),
  };
  const finish = (id: number, status: AgentRun["status"] = "completed", packages = 2) =>
    states.set(id, { ...(states.get(id) as AgentRun), status, packages });
  return { api, started, cancelled, finish };
}

/** Lets pending promises and zero-delay polls run. */
const flush = async () => {
  for (let i = 0; i < 10; i += 1) await new Promise((resolve) => setTimeout(resolve, 0));
};

const statuses = (queue: ReturnType<typeof createBulkQueue>) =>
  queue.getState().jobs.map((job) => job.status);

describe("blockRequest", () => {
  it("asks for whole chapters in mode lxx-tag and skips open proposals by default", () => {
    expect(blockRequest(block(1, 1, 50), settings)).toEqual({
      book: 1,
      fromChapter: 1,
      fromVerse: 1,
      toChapter: 50,
      profile: "p",
      mode: "lxx-tag",
      skipOpenProposals: true,
    });
  });

  it("redoes open proposals on request, sends caps and the Daniel text form only for Daniel", () => {
    const all: BulkSettings = {
      profile: "p",
      model: "m",
      redoOpen: true,
      textForm: "og",
      maxTokens: 1000,
      maxCostUsd: 2,
    };
    expect(blockRequest(block(27, 3), all)).toEqual({
      book: 27,
      fromChapter: 3,
      fromVerse: 1,
      toChapter: 3,
      profile: "p",
      model: "m",
      mode: "lxx-tag",
      textForm: "og",
      maxTokens: 1000,
      maxCostUsd: 2,
    });
    expect(blockRequest(block(1), all)).not.toHaveProperty("textForm");
    expect(blockRequest(block(1), all)).not.toHaveProperty("skipOpenProposals");
  });
});

describe("createBulkQueue", () => {
  it("runs one block at a time by default and starts the next when a run ends", async () => {
    const { api, finish } = fakeApi();
    const queue = createBulkQueue(api, { pollMs: 0 });

    expect(queue.enqueue([block(1), block(2), block(3)], settings)).toBe(true);
    await flush();
    expect(statuses(queue)).toEqual(["running", "pending", "pending"]);

    finish(100);
    await flush();
    expect(statuses(queue)).toEqual(["completed", "running", "pending"]);

    finish(101, "budget-exceeded");
    await flush();
    finish(102);
    await flush();
    expect(statuses(queue)).toEqual(["completed", "budget-exceeded", "completed"]);
    expect(queue.enqueue([block(4)], settings)).toBe(true);
  });

  it("keeps `parallel` runs going and raising it starts more at once", async () => {
    const { api } = fakeApi();
    const queue = createBulkQueue(api, { pollMs: 0 });
    queue.setParallel(2);
    queue.enqueue([block(1), block(2), block(3), block(4)], settings);
    await flush();
    expect(statuses(queue)).toEqual(["running", "running", "pending", "pending"]);

    queue.setParallel(9);
    await flush();
    expect(queue.getState().parallel).toBe(5);
    expect(statuses(queue)).toEqual(["running", "running", "running", "running"]);
    queue.cancelAll();
    await flush();
  });

  it("shows a block with nothing to do as such, not as an error, and a refused start as an error", async () => {
    const { api, finish } = fakeApi({ refuse: { 2: 404, 3: 400 } });
    const queue = createBulkQueue(api, { pollMs: 0 });
    queue.setParallel(3);
    queue.enqueue([block(1), block(2), block(3)], settings);
    await flush();
    finish(100, "completed", 0);
    await flush();
    // A run that found nothing at start completes without packages: also "nothing".
    expect(statuses(queue)).toEqual(["nothing", "nothing", "error"]);
  });

  it("cancel all drops the pending blocks and cancels the running runs", async () => {
    const { api, cancelled, started } = fakeApi();
    const queue = createBulkQueue(api, { pollMs: 0 });
    queue.enqueue([block(1), block(2), block(3)], settings);
    await flush();

    queue.cancelAll();
    await flush();

    expect(cancelled).toEqual([100]);
    expect(statuses(queue)).toEqual(["cancelled", "dropped", "dropped"]);
    expect(started).toHaveLength(1);
    expect(queue.enqueue([block(5)], settings)).toBe(true);
  });

  it("refuses a second start while blocks are open and notifies subscribers", async () => {
    const { api } = fakeApi();
    const queue = createBulkQueue(api, { pollMs: 0 });
    const listener = vi.fn();
    queue.subscribe(listener);
    queue.enqueue([block(1)], settings);
    expect(queue.enqueue([block(2)], settings)).toBe(false);
    expect(listener).toHaveBeenCalled();
    queue.clear();
    expect(queue.getState().jobs).toHaveLength(1);
    queue.cancelAll();
    await flush();
  });
});
