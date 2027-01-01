import type { QueryClient } from "@tanstack/react-query";
import { ApiError, api } from "@/lib/api";
import { libraryKeys } from "@/lib/library/api";
import { dropPicks } from "@/lib/library/refresh";
import { inTimeZone } from "@/lib/timeZone";
import { goalKeys, readingKeys, readingProblem } from "./api";
import type { GoalChange, GoalInput, StudyGoal } from "./goalTypes";

const BASE = "/study-goals";

const zoned = <T>(call: (timeZone: string) => Promise<T>) =>
  inTimeZone(call, (error) => readingProblem(error) === "timeZone");
const query = (timeZone: string) => `timeZone=${encodeURIComponent(timeZone)}`;

export const studyGoalsApi = {
  /** Open ones first, by due date. */
  list: async (signal?: AbortSignal, state?: "open") =>
    (
      await zoned((zone) =>
        api.get<{ goals: StudyGoal[] }>(
          `${BASE}?${state ? `state=${state}&` : ""}${query(zone)}`,
          signal,
        ),
      )
    ).goals,
  /** Null when there is none. */
  one: async (id: number, signal?: AbortSignal) => {
    try {
      return await zoned((zone) => api.get<StudyGoal>(`${BASE}/${id}?${query(zone)}`, signal));
    } catch (error) {
      if (error instanceof ApiError && error.status === 404) return null;
      throw error;
    }
  },
  create: (body: GoalInput) =>
    zoned((timeZone) => api.post<StudyGoal>(BASE, { ...body, timeZone })),
  update: (id: number, body: GoalChange) =>
    zoned((timeZone) => api.put<StudyGoal>(`${BASE}/${id}`, { ...body, timeZone })),
  remove: (id: number) => api.delete<void>(`${BASE}/${id}`),
};

/** Puts the answer of a write on screen; the lists load again, and what shows the readings the goal may have started. */
export function storeGoal(queryClient: QueryClient, goal: StudyGoal, userId?: number) {
  dropPicks(queryClient);
  queryClient.setQueryData(goalKeys.one(goal.id, userId), goal);
  void queryClient.invalidateQueries({ queryKey: goalKeys.lists });
  void queryClient.invalidateQueries({ queryKey: readingKeys.lists });
  void queryClient.invalidateQueries({ queryKey: libraryKeys.books });
}
