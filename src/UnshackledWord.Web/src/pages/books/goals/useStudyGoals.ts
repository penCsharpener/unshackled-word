import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/lib/auth/AuthContext";
import { goalKeys } from "@/lib/readings/api";
import { studyGoalsApi } from "@/lib/readings/goals";

/** The own study goals, open ones first. */
export function useStudyGoals() {
  const { user } = useAuth();
  return useQuery({
    queryKey: goalKeys.list(user?.userId),
    queryFn: ({ signal }) => studyGoalsApi.list(signal),
    enabled: !!user,
    staleTime: 0,
  });
}

/** One of them; `data` is null when there is none. */
export function useStudyGoal(id: number) {
  const { user } = useAuth();
  const query = useQuery({
    queryKey: goalKeys.one(id, user?.userId),
    queryFn: ({ signal }) => studyGoalsApi.one(id, signal),
    enabled: id > 0 && !!user,
    staleTime: 0,
  });
  return id > 0 ? query : { ...query, data: null };
}
