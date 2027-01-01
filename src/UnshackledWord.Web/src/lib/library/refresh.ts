import type { QueryClient } from "@tanstack/react-query";
import { bookNoteKeys } from "@/lib/bookNotes/api";
import { libraryKeys } from "./api";

/** What a picker offers names books, counts and the own progress: after a write none of it may come from the cache. */
export function dropPicks(queryClient: QueryClient) {
  queryClient.removeQueries({ queryKey: ["picker"], type: "inactive" });
  // one on screen (the form that has just been saved) asks again when it opens next
  void queryClient.invalidateQueries({ queryKey: ["picker"], refetchType: "none" });
}

/** After a correction, deletion or merge: drops the cached books and searches and reloads what is on screen. */
export function refreshLibrary(queryClient: QueryClient) {
  queryClient.removeQueries({ queryKey: libraryKeys.all, type: "inactive" });
  dropPicks(queryClient);
  void queryClient.invalidateQueries({ queryKey: libraryKeys.all });
  // a merge moves the notes on a book
  queryClient.removeQueries({ queryKey: bookNoteKeys.all, type: "inactive" });
  void queryClient.invalidateQueries({ queryKey: bookNoteKeys.all });
}
