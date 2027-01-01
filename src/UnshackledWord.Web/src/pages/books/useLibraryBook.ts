import { useQuery } from "@tanstack/react-query";
import { useAuth } from "@/lib/auth/AuthContext";
import { libraryApi, libraryKeys } from "@/lib/library/api";

/** The id of the address; 0 for anything that cannot be the id of a book. */
export function bookId(param: string | undefined): number {
  const id = /^\d+$/.test(param ?? "") ? Number(param) : 0;
  return id <= 2_147_483_647 ? id : 0;
}

/** The book of `/books/:id`; `data` is null when there is none. */
export function useLibraryBook(id: number) {
  const { user } = useAuth();
  return useQuery({
    queryKey: libraryKeys.book(id, user?.userId),
    queryFn: ({ signal }) => libraryApi.book(id, signal),
    enabled: id > 0 && !!user,
    // another user may have changed the book, and the edit form starts from this answer
    staleTime: 0,
  });
}
