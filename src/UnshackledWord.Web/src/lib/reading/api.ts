import { api } from "@/lib/api";
import type { ChapterRef } from "@/lib/bible/types";

export interface ChapterReading {
  /** missing until the first verse is ticked */
  passId?: number;
  passName?: string;
  /** read verse numbers, ascending */
  verses: number[];
}

export interface MarkRequest {
  passId?: number;
  verses: number[];
  read: boolean;
  /** language of the name of a new read-through */
  language: "de" | "en";
}

export interface MarkResponse {
  passId?: number;
  /** the verses that really changed */
  changed: number[];
}

/** One read-through ("Lesedurchgang") of the signed-in user. */
export interface ReadingPass {
  id: number;
  name: string;
  isActive: boolean;
  startedAt: string;
  finishedAt?: string;
  readVerses: number;
  totalVerses: number;
}

export interface MarkBookRequest {
  /** only this chapter; missing = the whole book */
  chapter?: number;
  passId: number;
  read: boolean;
  language: "de" | "en";
}

export interface ChapterOverview {
  chapter: number;
  /** first verse number, sent only when it is not 1 (Psalm 143 is numbered 2 to 13) */
  firstVerse?: number;
  read: number;
  total: number;
}

export interface BookOverview {
  bookId: number;
  read: number;
  total: number;
  chapters: ChapterOverview[];
}

/** Progress of one read-through; every total comes from here, never from the Bible structure. */
export interface PassOverview {
  passId: number;
  name: string;
  read: number;
  total: number;
  /** the chapter marked last; missing in an empty read-through */
  lastChapter?: ChapterRef;
  books: BookOverview[];
}

export interface PassPatch {
  name?: string;
  active?: true;
  finished?: true;
}

const path = (ref: ChapterRef) => `/reading/chapter/${ref.bookId}/${ref.chapter}`;

/** Reading progress of the signed-in user (roadmap 0038). */
export const readingApi = {
  chapter: (ref: ChapterRef, signal?: AbortSignal, passId?: number) =>
    api.get<ChapterReading>(
      passId === undefined ? path(ref) : `${path(ref)}?passId=${passId}`,
      signal,
    ),
  mark: (ref: ChapterRef, body: MarkRequest) => api.put<MarkResponse>(path(ref), body),
  markBook: (bookId: number, body: MarkBookRequest) =>
    api.put<{ passId?: number; changed: number }>(`/reading/book/${bookId}`, body),
  passes: (signal?: AbortSignal) => api.get<{ passes: ReadingPass[] }>("/reading/passes", signal),
  overview: (id: number, signal?: AbortSignal) =>
    api.get<PassOverview>(`/reading/passes/${id}/overview`, signal),
  createPass: (name: string) => api.post<ReadingPass>("/reading/passes", { name }),
  updatePass: (id: number, patch: PassPatch) =>
    api.patch<ReadingPass>(`/reading/passes/${id}`, patch),
  deletePass: (id: number) => api.delete<void>(`/reading/passes/${id}`),
};
