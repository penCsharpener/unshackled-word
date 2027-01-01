import { api } from "@/lib/api";

/** Same limit as the API (roadmap 0047.15); 5,000 books are checked by the server only. */
export const LIBRARY_FILE_MAX_BYTES = 10 * 1024 * 1024;

export interface LibraryImportDropped {
  /** Place of the book in the file, the first one is 1. */
  position: number;
  title?: string;
  /** `isbnExists`, `sameBook`, `twiceInFile` or `invalid`. */
  reason: string;
  /** For `invalid`: what is wrong. */
  field?: string;
  /** For `isbnExists` and `sameBook`: the book that is here. */
  bookId?: number;
}

export interface LibraryImportResult {
  preview: boolean;
  addedBooks: number;
  addedAuthors: number;
  addedPublishers: number;
  titles: string[];
  dropped: LibraryImportDropped[];
}

/** The library as a file, admins only. */
export const libraryFileApi = {
  export: () => api.download("/library/export", "library.json"),
  /** Without `preview=false` written out, nothing here writes: the server takes a missing value as "write". */
  import: (file: File, preview: boolean) => {
    const form = new FormData();
    form.append("file", file);
    return api.post<LibraryImportResult>(`/library/import?preview=${preview}`, form);
  },
};
