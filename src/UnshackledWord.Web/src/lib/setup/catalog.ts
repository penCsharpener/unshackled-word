import type {
  RunSetupRequest,
  SetupStep,
  SetupStepKey,
  SetupStepStatus,
  SetupTable,
} from "./types";

export type DisabledReason =
  "done" | "missing" | "notResumable" | "notWired" | "readOnly" | "jobRunning";

/**
 * Maintainer pages that continue where a step stops (roadmap 0031.8f): updates of the repo seed after the first start
 * (`/edit/imports`: morphology, mappings, revision, TSK curations, LXX tags) and the LXX review (`/edit/lxx`).
 */
export type SetupStepLink = { to: string; label: "imports" | "lxx" };
export const STEP_LINKS: Partial<Record<SetupStepKey, SetupStepLink[]>> = {
  morphology: [{ to: "/edit/imports", label: "imports" }],
  "tsk-curation": [{ to: "/edit/imports", label: "imports" }],
  "print-layouts-seed": [{ to: "/edit/imports", label: "imports" }],
  "ai-mappings": [{ to: "/edit/imports", label: "imports" }],
  "color-layers-seed": [{ to: "/edit/imports", label: "imports" }],
  "lxx-text": [{ to: "/edit/lxx", label: "lxx" }],
  "lxx-tags": [
    { to: "/edit/imports", label: "imports" },
    { to: "/edit/lxx", label: "lxx" },
  ],
  "composition-seed": [{ to: "/edit/imports", label: "imports" }],
  "strongs-german-seed": [{ to: "/edit/imports", label: "imports" }],
  "speaker-tags-seed": [{ to: "/edit/imports", label: "imports" }],
  "revision-seed": [{ to: "/edit/imports", label: "imports" }],
};

/**
 * Status from counts, the same rule the server applies (03-seed-catalog.md). The test server uses it; the
 * page never recomputes. A `note` ("nothing to import") makes a step that ran green even with 0 rows.
 */
export function stepStatus(
  tables: SetupTable[],
  missing: SetupStepKey[],
  failed: boolean,
  note?: string,
): SetupStepStatus {
  if (failed) return "amber";
  if (note) return "green";
  const filled = tables.filter((table) => table.rows > 0).length;
  if (tables.length > 0 && filled === tables.length) return "green";
  if (filled > 0) return "amber";
  return missing.length > 0 ? "grey" : "red";
}

/** "n von m Schritten fertig". */
export function summarize(steps: SetupStep[]): { done: number; total: number } {
  return { done: steps.filter((s) => s.status === "green").length, total: steps.length };
}

/**
 * Keys a run of this scope would start, in catalog order: red (also grey, once its prerequisites
 * are planned), or amber and resumable; wired; runnable. Only a run by key also takes a green re-runnable step. A step counts as green for the steps behind
 * it as soon as it is planned, so a chain can start `elb1871-verses` after `elb1871-text`.
 */
export function runnableKeys(steps: SetupStep[], scope: RunSetupRequest): SetupStepKey[] {
  const planned = new Set<SetupStepKey>();
  const green = new Set(steps.filter((s) => s.status === "green").map((s) => s.key));
  for (const step of steps) {
    if (!inScope(step, scope)) continue;
    if (step.optional && !("keys" in scope)) continue;
    const startable = step.status === "red" || step.status === "grey" || step.resumable;
    const wanted = step.status !== "green" ? startable : isRerun(step) && "keys" in scope;
    if (!wanted || !step.wired || !step.runnable) continue;
    if (step.status === "amber" && !step.resumable) continue;
    if (!step.requires.every((key) => green.has(key) || planned.has(key))) continue;
    planned.add(step.key);
  }
  return steps.filter((s) => planned.has(s.key)).map((s) => s.key);
}

function inScope(step: SetupStep, scope: RunSetupRequest): boolean {
  if ("all" in scope) return true;
  if ("group" in scope) return step.group === scope.group;
  return scope.keys.includes(step.key);
}

/** A green row that may run again on request (stats-views, strongs-composition): its button reads "Neu berechnen". */
export function isRerun(step: SetupStep): boolean {
  return step.status === "green" && step.rerunnable === true;
}

/** Why a row's button is disabled, or null. i18n key under `setup.disabled.*`. */
export function disabledReason(step: SetupStep, jobRunning: boolean): DisabledReason | null {
  if (!step.runnable) return "readOnly";
  if (!step.wired) return "notWired";
  if (step.status === "green" && !step.rerunnable) return "done";
  if (step.status === "grey") return "missing";
  if (step.status === "amber" && !step.resumable) return "notResumable";
  if (jobRunning) return "jobRunning";
  return null;
}
