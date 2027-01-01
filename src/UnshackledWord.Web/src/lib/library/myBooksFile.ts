import { api } from "@/lib/api";
import { inTimeZone } from "@/lib/timeZone";
import { libraryProblem } from "./api";

/** Same limit as the API (roadmap 0047.17); the other limits are checked by the server only. */
export const MY_BOOKS_FILE_MAX_BYTES = 20 * 1024 * 1024;

export type MyBooksPart = "book" | "reading" | "goal" | "note";

export interface MyBooksImportDropped {
  part: MyBooksPart;
  /** Place in the list of that part in the file, the first one is 1. */
  position: number;
  /** Title of the book, or name of the goal. */
  title?: string;
  /**
   * `readingExists`, `secondOpenReading`, `goalExists`, `goalWithoutBooks`, `noteExists`, `noteDiffers`, `bookInvalid`
   * or `invalid`.
   */
  reason: string;
  /** For `invalid` and `bookInvalid`: what is wrong. */
  field?: string;
}

export interface MyBooksImportResult {
  preview: boolean;
  addedBooks: number;
  addedAuthors: number;
  addedPublishers: number;
  /** Titles of the books added to the library. */
  titles: string[];
  addedReadings: number;
  addedEntries: number;
  /** Invalid entries of added readings. */
  skippedEntries: number;
  addedGoals: number;
  addedNotes: number;
  dropped: MyBooksImportDropped[];
  /** Added goals that lack some of their books. */
  incompleteGoals: { position: number; name: string; missing: number }[];
}

/** The own readings, study goals and notes as a file. */
export const myBooksFileApi = {
  export: () => api.download("/my-books/export", "my-books.json"),
  /** With `preview` nothing is written. */
  import: (file: File, preview: boolean) => {
    const form = new FormData();
    form.append("file", file);
    return inTimeZone(
      (zone) =>
        api.post<MyBooksImportResult>(
          `/my-books/import?preview=${preview}&timeZone=${encodeURIComponent(zone)}`,
          form,
        ),
      (error) => libraryProblem(error)?.code === "timeZone",
    );
  },
};
