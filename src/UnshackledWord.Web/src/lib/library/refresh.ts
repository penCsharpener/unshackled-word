import type { QueryClient } from "@tanstack/react-query";
import { libraryKeys } from "./api";

/** After a correction, deletion or merge: drops the cached books and searches and reloads what is on screen. */
export function refreshLibrary(queryClient: QueryClient) {
  queryClient.removeQueries({ queryKey: libraryKeys.all, type: "inactive" });
  queryClient.removeQueries({ queryKey: ["picker"], type: "inactive" });
  void queryClient.invalidateQueries({ queryKey: libraryKeys.all });
}
