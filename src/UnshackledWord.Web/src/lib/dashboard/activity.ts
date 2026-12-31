import { useQuery } from "@tanstack/react-query";
import { ApiError, api } from "@/lib/api";
import { useAuth } from "@/lib/auth/AuthContext";

export interface ActivityDay {
  /** Calendar day `yyyy-MM-dd` in the time zone of the request. */
  date: string;
  verses: number;
  reviews: number;
}

export interface Activity {
  today: string;
  /** 28 entries, oldest first, the last one is today. */
  days: ActivityDay[];
  currentStreak: number;
  longestStreak: number;
  /** Missing while there is too little reading to say it; `finishMonth` is `yyyy-MM`. */
  pace?: { versesPerDay: number; finishMonth: string };
}

const load = (timeZone: string, signal: AbortSignal) =>
  api.get<Activity>(`/dashboard/activity?timeZone=${encodeURIComponent(timeZone)}`, signal);

/** Activity in the time zone of the browser; in UTC when the server does not know that zone. */
async function loadActivity(signal: AbortSignal): Promise<Activity> {
  const timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";
  try {
    return await load(timeZone, signal);
  } catch (error) {
    if (timeZone === "UTC" || !(error instanceof ApiError) || error.status !== 400) throw error;
    return load("UTC", signal);
  }
}

/**
 * One slice of the activity. All callers share one query; each re-renders only when its slice changes, so `select` must
 * be a stable function. Callers mount together: one that mounts later would ask the server again.
 */
export function useActivity<T>(select: (activity: Activity) => T) {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: ["dashboard", "activity", user?.userId],
    queryFn: ({ signal }) => loadActivity(signal),
    enabled: status === "authenticated",
    staleTime: 0,
    select,
  });
}

/** Noon of a calendar day (`yyyy-MM-dd`, or `yyyy-MM` for its first day) in local time, so that no time zone shifts it. */
export function calendarDate(value: string): Date {
  const [year = 0, month = 1, day = 1] = value.split("-").map(Number);
  return new Date(year, month - 1, day, 12);
}
