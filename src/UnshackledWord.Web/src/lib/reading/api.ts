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

const path = (ref: ChapterRef) => `/reading/chapter/${ref.bookId}/${ref.chapter}`;

/** Reading progress of the signed-in user (roadmap 0038). */
export const readingApi = {
  chapter: (ref: ChapterRef, signal?: AbortSignal) => api.get<ChapterReading>(path(ref), signal),
  mark: (ref: ChapterRef, body: MarkRequest) => api.put<MarkResponse>(path(ref), body),
};
