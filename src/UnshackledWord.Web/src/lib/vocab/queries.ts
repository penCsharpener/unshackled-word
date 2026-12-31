import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/lib/auth/AuthContext";
import { getCourses } from "./api";

/**
 * The courses with the numbers of the signed-in user, asked anew on every visit. The user id is in the key, so the next
 * account never sees these numbers; invalidating `["vocab", "courses"]` covers this key too.
 */
export function useMyCourses() {
  const { status, user } = useAuth();
  return useQuery({
    queryKey: ["vocab", "courses", user?.userId],
    queryFn: ({ signal }) => getCourses(signal),
    enabled: status === "authenticated",
    staleTime: 0,
  });
}
