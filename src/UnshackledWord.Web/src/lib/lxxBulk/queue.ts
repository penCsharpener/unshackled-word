import { useSyncExternalStore } from "react";
import { agentApi } from "@/lib/agent/api";
import { createAgentChoiceStore } from "@/lib/agent/choiceStore";
import { POLL_MS } from "@/lib/agent/queries";
import { type AgentRun, isRunActive, type StartAgentRunRequest } from "@/lib/agent/types";
import { ApiError, describeApiError } from "@/lib/api";
import type { LxxBulkBlock } from "./blocks";

// Client-side queue of the LXX bulk tagging tab (Wartung "LXX-Tagging", 0.20.3). There is no server queue: the browser starts one
// agent run per block, at most `parallel` at a time, and the next one as soon as a run ends. The state lives in this module, so it
// keeps going while the maintainer switches tabs or navigates inside the SPA; a reload or closing the tab stops the blocks that have
// not started yet (runs already started go on on the server).

/** Profile and model of the bulk runs, remembered in this browser (own key, not shared with the Strong's texts). */
export const lxxBulkAgentChoice = createAgentChoiceStore("uw.lxxBulk.agent");

export type BulkJobStatus =
  | "pending"
  | "starting"
  | "running"
  | "completed"
  /** The block had nothing to do (every unit confirmed or with an open proposal): not an error. */
  | "nothing"
  | "failed"
  | "budget-exceeded"
  | "cancelled"
  /** Never started: "Alle abbrechen" dropped it. */
  | "dropped"
  /** The start was refused or the run's state could not be read. */
  | "error";

export interface BulkJob {
  id: number;
  block: LxxBulkBlock;
  status: BulkJobStatus;
  runId?: number;
  /** Last polled state of the run. */
  run?: AgentRun;
  error?: string;
}

export interface BulkSettings {
  profile: string;
  /** Absent = the profile's model. */
  model?: string;
  /** Caps per run (each block is its own run). */
  maxTokens?: number;
  maxCostUsd?: number;
  /** Also ask again about units that already have an open AI proposal (default: they are skipped). */
  redoOpen: boolean;
  /** Daniel only; absent = both text forms. */
  textForm?: "og" | "th";
}

export interface BulkQueueState {
  jobs: readonly BulkJob[];
  parallel: number;
  settings?: BulkSettings;
}

export interface BulkQueueApi {
  start: (body: StartAgentRunRequest) => Promise<AgentRun>;
  get: (id: number) => Promise<AgentRun>;
  cancel: (id: number) => Promise<AgentRun>;
}

export const MAX_PARALLEL = 5;
const MAX_POLL_ERRORS = 5;

const ACTIVE: ReadonlySet<BulkJobStatus> = new Set(["starting", "running"]);
export const isJobActive = (job: BulkJob): boolean => ACTIVE.has(job.status);
export const isJobOpen = (job: BulkJob): boolean => job.status === "pending" || isJobActive(job);

/** The estimate/start request of one block: whole chapters, mode `lxx-tag`, open proposals skipped unless `redoOpen`. */
export function blockRequest(block: LxxBulkBlock, settings: BulkSettings): StartAgentRunRequest {
  return {
    book: block.book,
    fromChapter: block.fromChapter,
    fromVerse: 1,
    toChapter: block.toChapter,
    profile: settings.profile,
    ...(settings.model ? { model: settings.model } : {}),
    mode: "lxx-tag",
    ...(settings.redoOpen ? {} : { skipOpenProposals: true }),
    ...(settings.textForm && block.book === DANIEL ? { textForm: settings.textForm } : {}),
    ...(settings.maxTokens ? { maxTokens: settings.maxTokens } : {}),
    ...(settings.maxCostUsd ? { maxCostUsd: settings.maxCostUsd } : {}),
  };
}

const DANIEL = 27;

/** The final job status of a run that is no longer active. */
function finalStatus(run: AgentRun): BulkJobStatus {
  if (run.status === "completed") return run.packages === 0 ? "nothing" : "completed";
  if (run.status === "failed" || run.status === "cancelled" || run.status === "budget-exceeded") {
    return run.status;
  }
  return "error";
}

export interface BulkQueue {
  getState: () => BulkQueueState;
  subscribe: (listener: () => void) => () => void;
  /** Replaces finished jobs by the blocks and starts them; refused (false) while jobs are still open. */
  enqueue: (blocks: readonly LxxBulkBlock[], settings: BulkSettings) => boolean;
  /** Runs at the same time (1..MAX_PARALLEL); raising it starts more right away. */
  setParallel: (parallel: number) => void;
  /** Drops the pending blocks and cancels the runs that are going (the package in flight finishes on the server). */
  cancelAll: () => void;
  /** Forgets finished jobs (only when nothing is open). */
  clear: () => void;
}

/** A queue over `api`; the app uses `lxxBulkQueue`, tests their own with a fake api. */
export function createBulkQueue(
  api: BulkQueueApi,
  options: { pollMs?: number; delay?: (ms: number) => Promise<void> } = {},
): BulkQueue {
  const pollMs = options.pollMs ?? POLL_MS;
  const delay =
    options.delay ?? ((ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms)));
  const listeners = new Set<() => void>();
  let state: BulkQueueState = { jobs: [], parallel: 1 };
  /** Jobs whose start is in flight when "cancel all" was pressed: cancelled as soon as their run id is known. */
  const cancelOnStart = new Set<number>();

  const emit = () => {
    for (const listener of listeners) listener();
  };

  const update = (id: number, patch: Partial<BulkJob>) => {
    state = {
      ...state,
      jobs: state.jobs.map((job) => (job.id === id ? { ...job, ...patch } : job)),
    };
    emit();
  };

  const job = (id: number) => state.jobs.find((j) => j.id === id);

  async function follow(id: number, runId: number) {
    let errors = 0;
    while (true) {
      await delay(pollMs);
      try {
        const run = await api.get(runId);
        errors = 0;
        if (isRunActive(run.status)) {
          update(id, { run });
          continue;
        }
        update(id, { run, status: finalStatus(run) });
        return;
      } catch (error) {
        errors += 1;
        if (errors >= MAX_POLL_ERRORS) {
          update(id, { status: "error", error: describeApiError(error, "") || undefined });
          return;
        }
      }
    }
  }

  async function launch(id: number) {
    const current = job(id);
    const settings = state.settings;
    if (!current || !settings) return;
    update(id, { status: "starting" });
    let run: AgentRun;
    try {
      run = await api.start(blockRequest(current.block, settings));
    } catch (error) {
      // 404: the range has nothing left to tag (all confirmed or with an open proposal); not an error.
      if (error instanceof ApiError && error.status === 404) update(id, { status: "nothing" });
      else update(id, { status: "error", error: describeApiError(error, "") || undefined });
      pump();
      return;
    }
    update(id, { status: "running", runId: run.id, run });
    if (cancelOnStart.delete(id)) {
      await api.cancel(run.id).catch(() => undefined);
    }
    if (isRunActive(run.status)) await follow(id, run.id);
    else update(id, { status: finalStatus(run) });
    pump();
  }

  function pump() {
    let active = state.jobs.filter(isJobActive).length;
    for (const next of state.jobs) {
      if (active >= state.parallel) break;
      if (next.status !== "pending") continue;
      active += 1;
      void launch(next.id);
    }
  }

  return {
    getState: () => state,
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    enqueue: (blocks, settings) => {
      if (state.jobs.some(isJobOpen) || blocks.length === 0) return false;
      state = {
        ...state,
        settings,
        jobs: blocks.map((block, index) => ({ id: index + 1, block, status: "pending" })),
      };
      emit();
      pump();
      return true;
    },
    setParallel: (parallel) => {
      const next = Math.min(MAX_PARALLEL, Math.max(1, Math.round(parallel) || 1));
      if (next === state.parallel) return;
      state = { ...state, parallel: next };
      emit();
      pump();
    },
    cancelAll: () => {
      const going = state.jobs.filter(isJobActive);
      state = {
        ...state,
        jobs: state.jobs.map((j) => (j.status === "pending" ? { ...j, status: "dropped" } : j)),
      };
      emit();
      for (const j of going) {
        if (j.runId === undefined) cancelOnStart.add(j.id);
        else void api.cancel(j.runId).catch(() => undefined);
      }
    },
    clear: () => {
      if (state.jobs.some(isJobOpen)) return;
      state = { ...state, jobs: [] };
      emit();
    },
  };
}

/** The queue of the app (agent endpoints, poll every 2 s). */
export const lxxBulkQueue = createBulkQueue({
  start: (body) => agentApi.start(body),
  get: (id) => agentApi.get(id),
  cancel: (id) => agentApi.cancel(id),
});

/** A slice of the queue state; the component re-renders only when the selected value changes (keep it a primitive or a stored object). */
export function useBulkQueue<T>(
  select: (state: BulkQueueState) => T,
  queue: BulkQueue = lxxBulkQueue,
): T {
  return useSyncExternalStore(queue.subscribe, () => select(queue.getState()));
}
